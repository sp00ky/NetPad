using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.Extensions.DependencyInjection;
using NetPad.Application.Events;
using NetPad.Apps;
using NetPad.Apps.AI;
using NetPad.Apps.Data.EntityFrameworkCore;
using NetPad.Apps.Data.EntityFrameworkCore.DataConnections;
using NetPad.Apps.Data.EntityFrameworkCore.DataConnections.MsSqlServer;
using NetPad.Apps.Data.EntityFrameworkCore.DataConnections.SQLite;
using NetPad.Apps.Data.EntityFrameworkCore.Scaffolding;
using NetPad.Data;
using NetPad.Data.Metadata;
using NetPad.Data.Security;
using NetPad.DotNet;
using NetPad.ExecutionModel;
using NetPad.ExecutionModel.External;
using NetPad.Events;
using NetPad.IO;
using NetPad.Presentation;
using NetPad.Scripts;
using RoslynPad.Editor;
using RoslynPad.Roslyn;
using System.Collections;
using System.Text;

namespace NetPad.Apps.Avalonia;

public sealed class MainWindow : Window
{
    private const string SampleScript = """
                                        ConnectionString.Dump();

                                        Agencies
                                            .Take(20)
                                            .ToList()
                                            .Dump();
                                        """;

    private static readonly IBrush WindowBackground = Brush.Parse("#f3f3f3");
    private static readonly IBrush ChromeBackground = Brush.Parse("#e1e1e1");
    private static readonly IBrush PanelBackground = Brush.Parse("#f3f3f3");
    private static readonly IBrush SurfaceBackground = Brush.Parse("#ffffff");
    private static readonly IBrush DividerBrush = Brush.Parse("#cccccc");
    private static readonly IBrush DividerContrastBrush = Brush.Parse("#bfbfbf");
    private static readonly IBrush TabStripBackground = Brush.Parse("#f3f3f3");
    private static readonly IBrush EditorBackground = Brush.Parse("#ffffff");
    private static readonly IBrush EditorForeground = Brush.Parse("#34314b");
    private static readonly IBrush PrimaryText = Brush.Parse("#34314b");
    private static readonly IBrush SecondaryText = Brush.Parse("#595959");
    private static readonly IBrush AccentBrush = Brush.Parse("#0d6efd");
    private static readonly IBrush ActionIconBrush = Brush.Parse("#595959");
    private static readonly IBrush ActionIconHoverBrush = Brushes.Black;
    private static readonly IBrush HoverBrush = Brush.Parse("#ebebeb");
    private static readonly IBrush FormControlBackground = Brush.Parse("#fafafa");
    private static readonly IBrush ActiveTabBackground = Brush.Parse("#ffffff");
    private static readonly IBrush InactiveTabBackground = Brush.Parse("#ececec");
    private static readonly IBrush SuccessText = Brush.Parse("#02c13d");
    private static readonly IBrush SuccessBackground = Brush.Parse("#d9f8e3");
    private static readonly IBrush StopText = Brush.Parse("#dc3545");
    private static readonly IBrush StopBackground = Brush.Parse("#f8d7da");
    private static readonly IBrush TreeLineBrush = Brush.Parse("#d9d9d9");

    private readonly TextBlock _assistantTranscript = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(8),
        Foreground = PrimaryText
    };

    private readonly StackPanel _resultsPanel = new()
    {
        Margin = new Thickness(10),
        Spacing = 10
    };

    private readonly TextBlock _statusText = new()
    {
        Text = "Ready",
        Foreground = SecondaryText,
        FontSize = 12
    };

    private readonly TextBlock _positionText = new()
    {
        Text = "Ln 1, Col 1",
        Foreground = SecondaryText,
        FontSize = 12
    };

    private readonly TextBox _assistantInput = new()
    {
        PlaceholderText = "Ask about the active script",
        Margin = new Thickness(10, 6),
        Background = SurfaceBackground,
        Foreground = PrimaryText,
        FontSize = 13
    };

    private readonly RoslynCodeEditor _codeEditor = new()
    {
        FontFamily = new FontFamily("Menlo, Consolas, monospace"),
        FontSize = 14,
        ShowLineNumbers = true,
        IsCodeFoldingEnabled = true,
        IsBraceCompletionEnabled = true,
        Background = EditorBackground,
        Foreground = EditorForeground,
        LineNumbersForeground = SecondaryText
    };

    private readonly RoslynHost _roslynHost = CreateRoslynHost();
    private readonly string[] _sdkOptions = [".NET 10", ".NET 9"];
    private readonly string[] _kindOptions = ["C# Program", "C# Statements", "C# Expression"];
    private readonly string[] _optimizeOptions = ["- Debug", "- Release"];
    private readonly List<string> _connectionOptions = ["None"];
    private readonly ServiceProvider _serviceProvider = CreateServiceProvider();
    private readonly StackPanel _connectionsPanel = new()
    {
        Margin = new Thickness(10, 8),
        Spacing = 8
    };

    private ComboBox? _connectionSelector;
    private DataConnection[] _dataConnections = [];
    private DatabaseServerConnection[] _databaseServers = [];
    private readonly Dictionary<Guid, DatabaseStructure> _databaseStructures = [];
    private readonly Dictionary<Guid, string> _databaseStructureErrors = [];
    private readonly HashSet<Guid> _loadingDatabaseStructures = [];
    private readonly HashSet<Guid> _expandedConnectionIds = [];
    private readonly StackPanel _scriptTabsPanel = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 2
    };

    private readonly List<ScriptTab> _scriptTabs =
    [
        new("Preview", SampleScript),
        new("Scratch", """
                       // Scratch tab
                       // Write another C# script here.

                       "Hello from Scratch".Dump();
                       """)
    ];

    private int _activeTabIndex;
    private string _selectedSdk = ".NET 10";
    private string _selectedKind = "C# Program";
    private string _selectedOptimize = "- Debug";
    private string _selectedConnection = "None";
    private IScriptRunner? _runningScriptRunner;
    private Guid? _runningScriptId;
    private EventSubscriptionToken? _appStatusSubscription;
    private bool _isEditorInitialized;
    private bool _isSwitchingTabs;

    public MainWindow()
    {
        Title = "NetPad Avalonia Preview";
        Width = 1280;
        Height = 840;
        MinWidth = 1100;
        MinHeight = 720;
        Background = WindowBackground;
        Content = BuildLayout();

        Opened += (_, _) => _ = OnOpenedAsync();
        Closed += (_, _) =>
        {
            _appStatusSubscription?.Dispose();
            _serviceProvider.Dispose();
        };
    }

    private Control BuildLayout()
    {
        var root = new DockPanel();
        root.Children.Add(BuildMenu());
        root.Children.Add(BuildStatusBar());
        root.Children.Add(BuildWorkspace());
        return root;
    }

    private static Control BuildMenu()
    {
        var menu = new Menu
        {
            Background = ChromeBackground,
            Foreground = PrimaryText,
            ItemsSource = new[]
            {
                new MenuItem { Header = "_File" },
                new MenuItem { Header = "_Edit" },
                new MenuItem { Header = "_View" },
                new MenuItem { Header = "_Help" }
            }
        };

        DockPanel.SetDock(menu, Dock.Top);
        return menu;
    }

    private Control BuildStatusBar()
    {
        var status = new Border
        {
            Background = ChromeBackground,
            BorderBrush = DividerBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(6, 3),
            Child = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto)
                },
                Children =
                {
                    _statusText,
                    _positionText
                }
            }
        };

        Grid.SetColumn(((Grid)status.Child).Children[1], 1);
        DockPanel.SetDock(status, Dock.Bottom);
        return status;
    }

    private Control BuildWorkspace()
    {
        var workspace = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(210)),
                new ColumnDefinition(new GridLength(4)),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(new GridLength(4)),
                new ColumnDefinition(new GridLength(300))
            }
        };

        workspace.Children.Add(BuildExplorer());
        workspace.Children.Add(BuildSplitter(column: 1));

        var editorAndResults = BuildEditorAndResults();
        Grid.SetColumn(editorAndResults, 2);
        workspace.Children.Add(editorAndResults);

        workspace.Children.Add(BuildSplitter(column: 3));

        var assistantPanel = BuildAssistantPanel();
        Grid.SetColumn(assistantPanel, 4);
        workspace.Children.Add(assistantPanel);

        return workspace;
    }

    private Control BuildExplorer()
    {
        var panel = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(new GridLength(1)),
                new RowDefinition(GridLength.Star)
            },
            Background = PanelBackground
        };

        panel.Children.Add(BuildConnectionsSection());
        panel.Children.Add(BuildHorizontalRule(row: 1));

        var scripts = BuildExplorerSection("Scripts", ["/", "Samples"]);
        Grid.SetRow(scripts, 2);
        panel.Children.Add(scripts);

        return panel;
    }

    private Control BuildConnectionsSection()
    {
        RenderConnections("Loading connections...");
        return new ScrollViewer { Content = _connectionsPanel };
    }

    private static Control BuildExplorerSection(string title, IEnumerable<string> items)
    {
        var stack = new StackPanel { Margin = new Thickness(10, 8), Spacing = 4 };
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = FontWeight.Bold,
            Foreground = PrimaryText,
            FontSize = 13
        });

        foreach (var item in items)
        {
            stack.Children.Add(new TextBlock
            {
                Text = item.StartsWith('/') ? $"+ {item}" : $"  + {item}",
                Foreground = item is "Chinook DB" or "/" ? Brush.Parse("#9a6700") : PrimaryText,
                FontSize = 13
            });
        }

        return stack;
    }

    private async Task LoadConnectionsAsync()
    {
        try
        {
            var repository = _serviceProvider.GetRequiredService<IDataConnectionRepository>();
            _dataConnections = (await repository.GetAllAsync()).OrderBy(x => x.Name).ToArray();
            _databaseServers = (await repository.GetAllServersAsync()).OrderBy(x => x.Name).ToArray();

            _connectionOptions.Clear();
            _connectionOptions.Add("None");
            _connectionOptions.AddRange(_dataConnections.Select(x => x.Name));

            RenderConnections();
            RefreshConnectionSelector();
        }
        catch (Exception ex)
        {
            RenderConnections($"Failed to load connections: {ex.Message}");
            _statusText.Text = "Connection load failed";
        }
    }

    private void RenderConnections(string? message = null)
    {
        _connectionsPanel.Children.Clear();
        _connectionsPanel.Children.Add(BuildConnectionsHeader());

        if (!string.IsNullOrWhiteSpace(message))
        {
            _connectionsPanel.Children.Add(new TextBlock
            {
                Text = message,
                Foreground = SecondaryText,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        if (_databaseServers.Length == 0 && _dataConnections.Length == 0)
        {
            _connectionsPanel.Children.Add(new TextBlock
            {
                Text = "No saved connections",
                Foreground = SecondaryText,
                FontSize = 12
            });
            return;
        }

        var tree = new TreeView
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Margin = new Thickness(-6, 0, 0, 0)
        };

        foreach (var server in _databaseServers)
        {
            var serverItem = CreateTreeItem(server.Name, isServer: true, icon: "server");

            foreach (var child in _dataConnections.OfType<DatabaseConnection>().Where(x => x.ServerId == server.Id))
                serverItem.Items.Add(CreateDatabaseConnectionItem(child));

            tree.Items.Add(serverItem);
        }

        foreach (var connection in _dataConnections.OfType<DatabaseConnection>().Where(x => x.ServerId == null))
            tree.Items.Add(CreateDatabaseConnectionItem(connection));

        foreach (var connection in _dataConnections.Where(x => x is not DatabaseConnection))
            tree.Items.Add(CreateTreeItem(connection.Name, icon: "database"));

        _connectionsPanel.Children.Add(tree);
    }

    private Control BuildConnectionsHeader()
    {
        var header = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            }
        };

        header.Children.Add(new TextBlock
        {
            Text = "Connections",
            FontWeight = FontWeight.Bold,
            Foreground = PrimaryText,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        });

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Children =
            {
                BuildAddSqliteConnectionButton(),
                BuildAddSqlServerConnectionButton()
            }
        };
        Grid.SetColumn(actions, 1);
        header.Children.Add(actions);

        return header;
    }

    private Button BuildAddSqliteConnectionButton()
    {
        var button = ToolbarIconButton("Add SQLite connection", "database-plus", 26, AccentBrush, Brushes.Transparent, Brushes.Transparent);
        button.Click += (_, _) => _ = AddSqliteConnectionAsync();
        return button;
    }

    private Button BuildAddSqlServerConnectionButton()
    {
        var button = ToolbarIconButton("Add SQL Server connection", "server-plus", 26, AccentBrush, Brushes.Transparent, Brushes.Transparent);
        button.Click += (_, _) => _ = AddSqlServerConnectionAsync();
        return button;
    }

    private async Task AddSqliteConnectionAsync()
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select SQLite database",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("SQLite databases")
                    {
                        Patterns = ["*.db", "*.sqlite", "*.sqlite3"],
                        MimeTypes = ["application/vnd.sqlite3", "application/x-sqlite3", "application/octet-stream"]
                    },
                    FilePickerFileTypes.All
                ]
            });

            var path = files.Count == 0 ? null : files[0].TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
                return;

            var repository = _serviceProvider.GetRequiredService<IDataConnectionRepository>();
            var name = GetUniqueConnectionName(System.IO.Path.GetFileNameWithoutExtension(path));
            var connection = new SQLiteDatabaseConnection(Guid.NewGuid(), name, new ScaffoldOptions())
            {
                DatabaseName = path
            };

            await repository.SaveAsync(connection);
            _selectedConnection = connection.Name;
            _expandedConnectionIds.Add(connection.Id);
            await LoadConnectionsAsync();
            _statusText.Text = $"Added SQLite connection: {connection.Name}";
        }
        catch (Exception ex)
        {
            _statusText.Text = $"Add connection failed: {ex.Message}";
        }
    }

    private async Task AddSqlServerConnectionAsync()
    {
        try
        {
            var connectionName = await SqlServerConnectionDialog.ShowAsync(
                this,
                TestSqlServerConnectionAsync,
                SaveSqlServerConnectionAsync);

            if (connectionName != null)
                _statusText.Text = $"Added SQL Server connection: {connectionName}";
        }
        catch (Exception ex)
        {
            _statusText.Text = $"Add SQL Server failed: {ex.Message}";
        }
    }

    private static string DefaultSqlServerConnectionStringAugment(SqlServerConnectionInput input)
    {
        return input.UseSqlAuthentication
            ? "TrustServerCertificate=True"
            : "Integrated Security=True;TrustServerCertificate=True";
    }

    private async Task<string> TestSqlServerConnectionAsync(SqlServerConnectionInput input)
    {
        var passwordProtector = _serviceProvider.GetRequiredService<IDataConnectionPasswordProtector>();
        var connection = new MsSqlServerDatabaseConnection(Guid.NewGuid(), input.Name, new ScaffoldOptions())
        {
            Host = input.Host,
            Port = string.IsNullOrWhiteSpace(input.Port) ? null : input.Port,
            DatabaseName = string.IsNullOrWhiteSpace(input.DatabaseName) ? null : input.DatabaseName,
            UserId = input.UseSqlAuthentication && !string.IsNullOrWhiteSpace(input.UserId) ? input.UserId : null,
            Password = input.UseSqlAuthentication && !string.IsNullOrWhiteSpace(input.Password) ? passwordProtector.Protect(input.Password) : null,
            ConnectionStringAugment = string.IsNullOrWhiteSpace(input.ConnectionStringAugment)
                ? DefaultSqlServerConnectionStringAugment(input)
                : input.ConnectionStringAugment
        };

        var result = await connection.TestConnectionAsync(passwordProtector);
        return result.Success
            ? result.Message ?? "Connection successful."
            : result.Message ?? "Connection failed.";
    }

    private async Task<string> SaveSqlServerConnectionAsync(SqlServerConnectionInput input)
    {
        var repository = _serviceProvider.GetRequiredService<IDataConnectionRepository>();
        var passwordProtector = _serviceProvider.GetRequiredService<IDataConnectionPasswordProtector>();
        var connection = new MsSqlServerDatabaseConnection(Guid.NewGuid(), GetUniqueConnectionName(input.Name), new ScaffoldOptions())
        {
            Host = input.Host,
            Port = string.IsNullOrWhiteSpace(input.Port) ? null : input.Port,
            DatabaseName = string.IsNullOrWhiteSpace(input.DatabaseName) ? null : input.DatabaseName,
            UserId = input.UseSqlAuthentication && !string.IsNullOrWhiteSpace(input.UserId) ? input.UserId : null,
            Password = input.UseSqlAuthentication && !string.IsNullOrWhiteSpace(input.Password) ? passwordProtector.Protect(input.Password) : null,
            ConnectionStringAugment = string.IsNullOrWhiteSpace(input.ConnectionStringAugment)
                ? DefaultSqlServerConnectionStringAugment(input)
                : input.ConnectionStringAugment
        };

        await repository.SaveAsync(connection);
        _selectedConnection = connection.Name;
        _expandedConnectionIds.Add(connection.Id);
        await LoadConnectionsAsync();

        return connection.Name;
    }

    private string GetUniqueConnectionName(string baseName)
    {
        if (string.IsNullOrWhiteSpace(baseName))
            baseName = "SQLite";

        var existingNames = _dataConnections.Select(x => x.Name)
            .Concat(_databaseServers.Select(x => x.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!existingNames.Contains(baseName))
            return baseName;

        for (var i = 2; ; i++)
        {
            var candidate = $"{baseName} {i}";
            if (!existingNames.Contains(candidate))
                return candidate;
        }
    }

    private TreeViewItem CreateDatabaseConnectionItem(DatabaseConnection connection)
    {
        var item = CreateTreeItem(connection.Name, icon: "database");
        item.Tag = connection;
        item.IsExpanded = _expandedConnectionIds.Contains(connection.Id);
        item.PointerPressed += (_, _) => SelectConnection(connection);
        item.Expanded += (_, args) =>
        {
            if (ReferenceEquals(args.Source, item))
                _ = LoadDatabaseStructureAsync(connection);
        };
        item.Collapsed += (_, args) =>
        {
            if (ReferenceEquals(args.Source, item))
                _expandedConnectionIds.Remove(connection.Id);
        };

        PopulateDatabaseConnectionItem(item, connection);
        return item;
    }

    private void PopulateDatabaseConnectionItem(TreeViewItem item, DatabaseConnection connection)
    {
        item.Items.Clear();
        if (_loadingDatabaseStructures.Contains(connection.Id))
        {
            item.Items.Add(CreateTreeItem("Loading schema...", isMuted: true));
            return;
        }

        if (_databaseStructureErrors.TryGetValue(connection.Id, out var error))
        {
            item.Items.Add(CreateTreeItem($"Schema error: {error}", isError: true));
            return;
        }

        if (_databaseStructures.TryGetValue(connection.Id, out var structure))
        {
            PopulateDatabaseStructure(item, structure);
            return;
        }

        item.Items.Add(CreateTreeItem("Expand to load schema", isMuted: true));
    }

    private void PopulateDatabaseStructure(TreeViewItem connectionItem, DatabaseStructure structure)
    {
        foreach (var schema in structure.Schemas)
        {
            var schemaPrefix = string.IsNullOrWhiteSpace(schema.Name) ? string.Empty : $"{schema.Name}.";
            foreach (var table in schema.Tables.OrderBy(x => x.DisplayName))
            {
                var tableItem = CreateTreeItem($"{schemaPrefix}{table.DisplayName}", icon: "table");
                connectionItem.Items.Add(tableItem);

                var columnsItem = CreateTreeItem($"Columns ({table.Columns.Count})", icon: "columns", isMuted: true);
                tableItem.Items.Add(columnsItem);

                foreach (var column in table.Columns.OrderBy(x => x.Order ?? int.MaxValue).ThenBy(x => x.Name))
                {
                    var key = column.IsPrimaryKey ? " PK" : column.IsForeignKey ? " FK" : string.Empty;
                    columnsItem.Items.Add(CreateTreeItem($"{column.Name}: {column.ClrType}{key}", icon: "column", isMuted: true));
                }

                if (table.Indexes.Count > 0)
                {
                    var indexesItem = CreateTreeItem($"Indexes ({table.Indexes.Count})", icon: "group", isMuted: true);
                    tableItem.Items.Add(indexesItem);

                    foreach (var index in table.Indexes.OrderBy(x => x.Name))
                    {
                        var uniqueness = index.IsUnique ? " unique" : string.Empty;
                        indexesItem.Items.Add(CreateTreeItem($"{index.Name}{uniqueness}: {string.Join(", ", index.Columns)}", icon: "index", isMuted: true));
                    }
                }

                if (table.Navigations.Count > 0)
                {
                    var relationshipsItem = CreateTreeItem($"Relationships ({table.Navigations.Count})", icon: "group", isMuted: true);
                    tableItem.Items.Add(relationshipsItem);

                    foreach (var navigation in table.Navigations.OrderBy(x => x.Name))
                    {
                        var target = string.IsNullOrWhiteSpace(navigation.ClrType)
                            ? navigation.Target
                            : $"{navigation.Target}: {navigation.ClrType}";
                        relationshipsItem.Items.Add(CreateTreeItem($"{navigation.Name} -> {target}", icon: "relationship", isMuted: true));
                    }
                }
            }
        }
    }

    private static TreeViewItem CreateTreeItem(
        string text,
        bool isServer = false,
        string? icon = null,
        bool isMuted = false,
        bool isError = false)
    {
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            Children =
            {
                IconView(icon ?? (isServer ? "server" : "database"), isError ? Brushes.Firebrick : isServer ? Brush.Parse("#9a6700") : SecondaryText, 14),
                new TextBlock
                {
                    Text = text,
                    Foreground = isError ? Brushes.Firebrick : isMuted ? SecondaryText : isServer ? Brush.Parse("#9a6700") : PrimaryText,
                    FontWeight = isServer ? FontWeight.SemiBold : FontWeight.Normal,
                    FontSize = 13,
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            }
        };

        return new TreeViewItem
        {
            Header = header,
            MinHeight = 24,
            Padding = new Thickness(0, 1),
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0)
        };
    }

    private void RefreshConnectionSelector()
    {
        if (_connectionSelector == null)
            return;

        _connectionSelector.ItemsSource = null;
        _connectionSelector.ItemsSource = _connectionOptions;

        if (!_connectionOptions.Contains(_selectedConnection))
            _selectedConnection = "None";

        _connectionSelector.SelectedItem = _selectedConnection;
    }

    private void SelectConnection(DatabaseConnection connection)
    {
        _selectedConnection = connection.Name;
        if (_connectionSelector != null)
            _connectionSelector.SelectedItem = _selectedConnection;
    }

    private async Task LoadDatabaseStructureAsync(DatabaseConnection connection)
    {
        _expandedConnectionIds.Add(connection.Id);
        RenderConnections();

        if (_databaseStructures.ContainsKey(connection.Id) || _loadingDatabaseStructures.Contains(connection.Id))
        {
            return;
        }

        _loadingDatabaseStructures.Add(connection.Id);
        _databaseStructureErrors.Remove(connection.Id);
        RenderConnections();

        try
        {
            var factory = _serviceProvider.GetRequiredService<IDatabaseConnectionMetadataProviderFactory>();
            var provider = factory.Create(connection);
            _databaseStructures[connection.Id] = await provider.GetDatabaseStructureAsync(connection);
            _statusText.Text = $"Loaded schema for {connection.Name}";
        }
        catch (Exception ex)
        {
            _databaseStructureErrors[connection.Id] = ex.Message;
            _statusText.Text = $"Schema load failed for {connection.Name}";
        }
        finally
        {
            _loadingDatabaseStructures.Remove(connection.Id);
            RenderConnections();
        }
    }

    private Control BuildEditorAndResults()
    {
        var surface = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(new GridLength(30)),
                new RowDefinition(new GridLength(1)),
                new RowDefinition(GridLength.Star),
                new RowDefinition(new GridLength(4)),
                new RowDefinition(GridLength.Star)
            },
            Background = SurfaceBackground
        };

        surface.Children.Add(BuildScriptTabStrip());
        surface.Children.Add(BuildHorizontalRule(row: 1));

        var editor = BuildEditorSurface();
        Grid.SetRow(editor, 2);
        surface.Children.Add(editor);

        surface.Children.Add(BuildSplitter(row: 3));

        var results = BuildResultsSurface();
        Grid.SetRow(results, 4);
        surface.Children.Add(results);

        return surface;
    }

    private Control BuildScriptTabStrip()
    {
        RenderScriptTabs();

        var newTabButton = ToolbarIconButton("New script", "plus", 28, ActionIconBrush, Brushes.Transparent, Brushes.Transparent);
        newTabButton.Margin = new Thickness(4, 2, 8, 2);
        newTabButton.Click += (_, _) => AddScriptTab();

        var stripGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            Children =
            {
                new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = _scriptTabsPanel
                },
                newTabButton
            }
        };
        Grid.SetColumn(newTabButton, 1);

        return new Border
        {
            Background = TabStripBackground,
            Padding = new Thickness(8, 0, 0, 0),
            Child = stripGrid
        };
    }

    private Control BuildEditorSurface()
    {
        var surface = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(new GridLength(30)),
                new RowDefinition(GridLength.Star)
            },
            Background = SurfaceBackground
        };

        surface.Children.Add(BuildRunToolbar());

        _codeEditor.TextChanged += (_, _) => OnEditorTextChanged();
        _codeEditor.KeyUp += (_, _) => UpdateCaretPosition();
        _codeEditor.PointerReleased += (_, _) => UpdateCaretPosition();
        var editorHost = new Border
        {
            Background = EditorBackground,
            Padding = new Thickness(0, 6, 8, 0),
            Child = _codeEditor
        };
        editorHost.PointerPressed += (_, _) => FocusCodeEditor();
        Grid.SetRow(editorHost, 1);
        surface.Children.Add(editorHost);

        return surface;
    }

    private Control BuildRunToolbar()
    {
        var leftTools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };

        var runButton = ToolbarIconButton("Run", "play", 30, SuccessText, SuccessBackground, Brush.Parse("#98edb5"));
        runButton.Click += (_, _) => _ = RunCurrentScriptAsync();
        leftTools.Children.Add(runButton);

        var stopButton = ToolbarIconButton("Stop", "stop", 30, StopText, StopBackground, Brush.Parse("#f1aeb5"));
        stopButton.Click += (_, _) => _ = StopCurrentScriptAsync();
        leftTools.Children.Add(stopButton);

        leftTools.Children.Add(ToolbarIconButton("Save", "save", 30, ActionIconBrush, Brushes.Transparent, Brushes.Transparent));
        leftTools.Children.Add(ToolbarIconButton("Script properties", "wrench", 30, ActionIconBrush, Brushes.Transparent, Brushes.Transparent));

        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(10, 3, 8, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                leftTools,
                ToolbarDivider(),
                LabeledSelector("SDK:", _sdkOptions, _selectedSdk, 92, value => _selectedSdk = value),
                LabeledSelector("Kind:", _kindOptions, _selectedKind, 112, value => _selectedKind = value),
                LabeledSelector("Optimize:", _optimizeOptions, _selectedOptimize, 92, value => _selectedOptimize = value),
                LabeledSelector("Connection:", _connectionOptions, _selectedConnection, 120, value => _selectedConnection = value),
                ReferenceLink()
            }
        };

        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = toolbar
        };
    }

    private static Control ToolbarDivider()
    {
        return new Border
        {
            Width = 1,
            Height = 18,
            Background = DividerContrastBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static Control ReferenceLink()
    {
        return new Button
        {
            Content = "0 References",
            Height = 24,
            MinHeight = 0,
            Padding = new Thickness(8, 0),
            Background = Brushes.Transparent,
            Foreground = AccentBrush,
            BorderBrush = DividerBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            FontSize = 12,
            VerticalContentAlignment = VerticalAlignment.Center
        };
    }

    private Control LabeledSelector(string label, IReadOnlyList<string> values, string selectedValue, double width, Action<string> onChanged)
    {
        var selectedIndex = 0;
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] == selectedValue)
            {
                selectedIndex = i;
                break;
            }
        }

        var comboBox = new ComboBox
        {
            SelectedIndex = selectedIndex,
            ItemsSource = values,
            Width = width,
            Height = 24,
            MinHeight = 0,
            MinWidth = 0,
            FontSize = 12,
            Foreground = PrimaryText,
            Background = FormControlBackground,
            BorderBrush = DividerBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(8, 0)
        };
        comboBox.SelectionChanged += (_, _) =>
        {
            if (comboBox.SelectedItem is not string selected)
                return;

            onChanged(selected);
            _statusText.Text = $"{label.TrimEnd(':')} set to {selected}";
        };

        if (label == "Connection:")
            _connectionSelector = comboBox;

        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock
                {
                    Text = label,
                    Foreground = SecondaryText,
                    FontWeight = FontWeight.Bold,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 12
                },
                comboBox
            }
        };
    }

    private Control BuildResultsSurface()
    {
        var surface = new Grid
        {
            Background = SurfaceBackground,
            RowDefinitions =
            {
                new RowDefinition(new GridLength(32)),
                new RowDefinition(GridLength.Star)
            }
        };

        surface.Children.Add(new Border
        {
            Background = SurfaceBackground,
            BorderBrush = DividerBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(8, 0, 0, 0),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    ResultTab("Results", isActive: true),
                    ResultTab("SQL"),
                    ResultTab("Output"),
                    ResultTab("Code")
                }
            }
        });

        var content = BuildResultsContent();
        Grid.SetRow(content, 1);
        surface.Children.Add(content);

        return surface;
    }

    private static Control ResultTab(string text, bool isActive = false)
    {
        return new Border
        {
            Background = isActive ? ActiveTabBackground : Brushes.Transparent,
            BorderBrush = isActive ? AccentBrush : Brushes.Transparent,
            BorderThickness = new Thickness(0, 0, 0, 2),
            Padding = new Thickness(8, 0),
            Margin = new Thickness(0, 0, 4, 0),
            MinWidth = 52,
            Child = new TextBlock
            {
                Text = text,
                Foreground = isActive ? PrimaryText : SecondaryText,
                FontWeight = isActive ? FontWeight.SemiBold : FontWeight.Normal,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            }
        };
    }

    private Control BuildResultsContent()
    {
        _resultsPanel.Children.Add(ResultBlock("Ready", ["Run the active script to populate results."]));
        return new ScrollViewer { Content = _resultsPanel };
    }

    private static Control ResultBlock(string title, IReadOnlyList<string> rows)
    {
        var stack = new StackPanel();
        stack.Children.Add(new Border
        {
            Background = AccentBrush,
            Padding = new Thickness(6, 2),
            Child = new TextBlock { Text = title, Foreground = Brushes.White, FontWeight = FontWeight.Bold }
        });

        foreach (var row in rows)
        {
            stack.Children.Add(new Border
            {
                Background = SurfaceBackground,
                BorderBrush = AccentBrush,
                BorderThickness = new Thickness(1, 0, 1, 1),
                Padding = new Thickness(6, 2),
                Child = new TextBlock { Text = row, Foreground = PrimaryText }
            });
        }

        return stack;
    }

    private Control BuildAssistantPanel()
    {
        var panel = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(new GridLength(32)),
                new RowDefinition(GridLength.Star),
                new RowDefinition(new GridLength(40))
            },
            Background = PanelBackground
        };

        panel.Children.Add(new TextBlock
        {
            Text = "Assistant",
            Foreground = PrimaryText,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0),
            FontSize = 14
        });

        var scroll = new ScrollViewer
        {
            Content = _assistantTranscript,
            Background = SurfaceBackground
        };
        Grid.SetRow(scroll, 1);
        panel.Children.Add(scroll);

        _assistantInput.KeyDown += (_, ev) =>
        {
            if (ev.Key != Key.Enter || string.IsNullOrWhiteSpace(_assistantInput.Text))
                return;

            var message = _assistantInput.Text;
            _assistantInput.Text = string.Empty;
            ev.Handled = true;
            _ = SendAssistantMessageAsync(message);
        };
        Grid.SetRow(_assistantInput, 2);
        panel.Children.Add(_assistantInput);

        return panel;
    }

    private static Control BuildSplitter(int? column = null, int? row = null)
    {
        var splitter = new GridSplitter
        {
            Background = DividerBrush
        };

        if (column.HasValue)
        {
            splitter.ResizeDirection = GridResizeDirection.Columns;
            Grid.SetColumn(splitter, column.Value);
        }

        if (row.HasValue)
        {
            splitter.ResizeDirection = GridResizeDirection.Rows;
            Grid.SetRow(splitter, row.Value);
        }

        return splitter;
    }

    private static Control BuildHorizontalRule(int row)
    {
        var border = new Border { Background = DividerBrush };
        Grid.SetRow(border, row);
        return border;
    }

    private async Task SendAssistantMessageAsync(string message)
    {
        try
        {
            _assistantTranscript.Text += $"{Environment.NewLine}> {message}{Environment.NewLine}";
            var service = new AssistantSessionService(new FakeStreamingModelProvider());
            var request = new AssistantRequest(
                [new ChatMessage(ChatRole.User, message)],
                new ScriptContext(
                    ActiveTab.Name.ToLowerInvariant(),
                    ActiveTab.Name,
                    GetEditorText(),
                    TargetFramework: _selectedSdk,
                    ConnectionName: _selectedConnection));

            await foreach (var assistantEvent in service.SendAsync(request))
            {
                if (assistantEvent is AssistantEvent.MessageDelta delta)
                {
                    _assistantTranscript.Text += delta.Text;
                }
            }

            _assistantTranscript.Text += Environment.NewLine;
        }
        catch (Exception ex)
        {
            _assistantTranscript.Text = $"Assistant failed to start: {ex.Message}";
        }
    }

    private string GetEditorText()
    {
        return _codeEditor.Text ?? string.Empty;
    }

    private ScriptTab ActiveTab => _scriptTabs[_activeTabIndex];

    private void OnEditorTextChanged()
    {
        if (!_isSwitchingTabs && _scriptTabs.Count > 0)
            ActiveTab.Text = GetEditorText();

        UpdateCaretPosition();
    }

    private void AddScriptTab()
    {
        SaveActiveTabText();

        var nextNumber = _scriptTabs.Count + 1;
        _scriptTabs.Add(new ScriptTab($"Script {nextNumber}", """
                                                      // New script

                                                      """));
        SelectScriptTab(_scriptTabs.Count - 1);
    }

    private void CloseScriptTab(int index)
    {
        if (index < 0 || index >= _scriptTabs.Count)
            return;

        if (_scriptTabs.Count == 1)
        {
            _scriptTabs[0].Text = string.Empty;
            SelectScriptTab(0, saveCurrent: false);
            return;
        }

        _scriptTabs.RemoveAt(index);
        if (_activeTabIndex >= _scriptTabs.Count)
            _activeTabIndex = _scriptTabs.Count - 1;
        else if (index < _activeTabIndex)
            _activeTabIndex--;

        SelectScriptTab(_activeTabIndex, saveCurrent: index != _activeTabIndex);
    }

    private void SelectScriptTab(int index, bool saveCurrent = true)
    {
        if (index < 0 || index >= _scriptTabs.Count)
            return;

        if (saveCurrent)
            SaveActiveTabText();

        _activeTabIndex = index;
        RenderScriptTabs();

        if (!_isEditorInitialized)
            return;

        _isSwitchingTabs = true;
        try
        {
            _codeEditor.Text = ActiveTab.Text;
            _codeEditor.CaretOffset = Math.Clamp(_codeEditor.CaretOffset, 0, GetEditorText().Length);
            _codeEditor.RefreshHighlighting();
            UpdateCaretPosition();
            _statusText.Text = $"Active tab: {ActiveTab.Name}";
        }
        finally
        {
            _isSwitchingTabs = false;
        }

        FocusCodeEditor();
    }

    private void SaveActiveTabText()
    {
        if (_isEditorInitialized && _scriptTabs.Count > 0 && _activeTabIndex >= 0 && _activeTabIndex < _scriptTabs.Count)
            ActiveTab.Text = GetEditorText();
    }

    private void RenderScriptTabs()
    {
        _scriptTabsPanel.Children.Clear();

        for (var i = 0; i < _scriptTabs.Count; i++)
        {
            _scriptTabsPanel.Children.Add(BuildScriptTab(i));
        }
    }

    private Control BuildScriptTab(int index)
    {
        var isActive = index == _activeTabIndex;
        var tab = _scriptTabs[index];

        var title = new TextBlock
        {
            Text = tab.Name,
            Foreground = isActive ? PrimaryText : SecondaryText,
            FontWeight = isActive ? FontWeight.SemiBold : FontWeight.Normal,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center
        };

        var close = new TextBlock
        {
            Text = "x",
            Foreground = SecondaryText,
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        close.PointerPressed += (_, ev) =>
        {
            ev.Handled = true;
            CloseScriptTab(index);
        };

        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                IconView("script", isActive ? AccentBrush : SecondaryText, 13),
                title,
                close
            }
        };

        var border = new Border
        {
            Background = isActive ? ActiveTabBackground : InactiveTabBackground,
            BorderBrush = DividerBrush,
            BorderThickness = isActive ? new Thickness(1, 1, 1, 0) : new Thickness(1, 1, 1, 1),
            CornerRadius = new CornerRadius(3, 3, 0, 0),
            Padding = new Thickness(9, 0, 8, 0),
            MinWidth = 96,
            Height = 28,
            Child = content
        };
        border.PointerPressed += (_, _) => SelectScriptTab(index);
        return border;
    }

    private static Button ToolbarIconButton(
        string tooltip,
        string icon,
        double size,
        IBrush foreground,
        IBrush background,
        IBrush borderBrush)
    {
        var button = new Button
        {
            Content = IconView(icon, foreground, 14),
            Width = size,
            Height = 24,
            MinHeight = 0,
            MinWidth = 0,
            Padding = new Thickness(0),
            Background = background,
            Foreground = foreground,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };

        ToolTip.SetTip(button, tooltip);
        button.PointerEntered += (_, _) =>
        {
            button.Background = ReferenceEquals(background, Brushes.Transparent) ? HoverBrush : background;
            button.Foreground = ReferenceEquals(background, Brushes.Transparent) ? ActionIconHoverBrush : foreground;
            SetIconBrush(button.Content, button.Foreground);
        };
        button.PointerExited += (_, _) =>
        {
            button.Background = background;
            button.Foreground = foreground;
            SetIconBrush(button.Content, foreground);
        };

        return button;
    }

    private static void SetIconBrush(object? content, IBrush brush)
    {
        if (content is Viewbox { Child: global::Avalonia.Controls.Shapes.Path path })
        {
            path.Stroke = brush;
            if (path.Fill is not null && !ReferenceEquals(path.Fill, Brushes.Transparent))
                path.Fill = brush;
        }
    }

    private static Control IconView(string icon, IBrush foreground, double size)
    {
        var data = icon switch
        {
            "play" => "M6,4 L18,12 L6,20 Z",
            "stop" => "M6,6 L18,6 L18,18 L6,18 Z",
            "save" => "M5,3 L17,3 L21,7 L21,21 L3,21 L3,3 Z M7,5 L7,10 L16,10 L16,5 Z M8,15 L8,20 L16,20 L16,15 Z",
            "wrench" => "M19,4 L21,6 L16,11 L13,8 Z M14,10 L6,18 L4,16 L12,8 Z M5,15 L9,19 L7,21 L3,17 Z",
            "plus" => "M11,5 L13,5 L13,11 L19,11 L19,13 L13,13 L13,19 L11,19 L11,13 L5,13 L5,11 L11,11 Z",
            "database" => "M5,7 C5,4 19,4 19,7 L19,17 C19,20 5,20 5,17 Z M5,7 C5,10 19,10 19,7 M5,12 C5,15 19,15 19,12",
            "database-plus" => "M4,7 C4,4 16,4 16,7 L16,15 C16,17 4,17 4,15 Z M4,7 C4,9 16,9 16,7 M4,11 C4,13 16,13 16,11 M19,12 L21,12 L21,15 L24,15 L24,17 L21,17 L21,20 L19,20 L19,17 L16,17 L16,15 L19,15 Z",
            "server" => "M4,5 L20,5 L20,10 L4,10 Z M4,14 L20,14 L20,19 L4,19 Z M7,7 L7,8 M7,16 L7,17",
            "server-plus" => "M3,5 L16,5 L16,10 L3,10 Z M3,14 L16,14 L16,19 L3,19 Z M6,7 L6,8 M6,16 L6,17 M20,8 L22,8 L22,12 L26,12 L26,14 L22,14 L22,18 L20,18 L20,14 L16,14 L16,12 L20,12 Z",
            "table" => "M4,5 L20,5 L20,19 L4,19 Z M4,10 L20,10 M10,5 L10,19 M15,5 L15,19",
            "columns" => "M5,5 L10,5 L10,19 L5,19 Z M14,5 L19,5 L19,19 L14,19 Z",
            "column" => "M9,4 L15,4 L15,20 L9,20 Z M7,4 L17,4 M7,20 L17,20",
            "group" => "M4,6 L20,6 L20,10 L4,10 Z M6,14 L18,14 L18,18 L6,18 Z",
            "index" => "M6,5 L18,5 M6,10 L15,10 M6,15 L18,15 M6,20 L13,20",
            "relationship" => "M6,7 C10,7 10,17 14,17 L18,17 M16,14 L19,17 L16,20",
            "script" => "M8,4 L4,12 L8,20 M16,4 L20,12 L16,20 M14,5 L10,19",
            _ => "M5,5 L19,5 L19,19 L5,19 Z"
        };

        return new Viewbox
        {
            Width = size,
            Height = size,
            Child = new global::Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(data),
                Stroke = foreground,
                StrokeThickness = 1.8,
                StrokeLineCap = PenLineCap.Round,
                Fill = icon is "play" or "stop" or "plus" ? foreground : Brushes.Transparent,
                Width = 24,
                Height = 24,
                Stretch = Stretch.Uniform
            }
        };
    }

    private void UpdateCaretPosition()
    {
        var text = GetEditorText();
        var caret = Math.Clamp(_codeEditor.CaretOffset, 0, text.Length);
        var line = 1;
        var column = 1;

        for (var i = 0; i < caret; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                column = 1;
            }
            else
            {
                column++;
            }
        }

        _positionText.Text = $"Ln {line}, Col {column}";
    }

    private async Task InitializeCodeEditorAsync()
    {
        if (_isEditorInitialized)
            return;

        _isEditorInitialized = true;

        await _codeEditor.InitializeAsync(
            _roslynHost,
            new ClassificationHighlightColors(),
            Directory.GetCurrentDirectory(),
            ActiveTab.Text,
            SourceCodeKind.Script);

        _codeEditor.RefreshHighlighting();
        _statusText.Text = $"Editor ready ({ActiveTab.Text.Length} chars)";
    }

    private void FocusCodeEditor()
    {
        _codeEditor.Focus();
        _codeEditor.TextArea.Focus();
    }

    private static RoslynHost CreateRoslynHost()
    {
        var references = RoslynHostReferences.NamespaceDefault.With(
            assemblyReferences:
            [
                typeof(object).Assembly,
                typeof(Enumerable).Assembly,
                typeof(CSharpScript).Assembly,
                typeof(DumpExtension).Assembly
            ],
            typeNamespaceImports:
            [
                typeof(Console),
                typeof(Enumerable),
                typeof(DumpExtension)
            ]);

        return new RoslynHost(
            additionalAssemblies:
            [
                typeof(GlyphExtensions).Assembly,
                typeof(RoslynCodeEditor).Assembly
            ],
            references: references,
            disabledDiagnostics: null,
            analyzerConfigFiles: null);
    }

    private static ServiceProvider CreateServiceProvider()
    {
        var services = new ServiceCollection();
        services.AddCoreServices();
        services.AddLogging();
        services.AddExternalExecutionModel();
        services
            .AddDataConnectionFeature()
            .AddEntityFrameworkCoreDataConnectionDriver();

        return services.BuildServiceProvider(validateScopes: true);
    }

    private async Task OnOpenedAsync()
    {
        try
        {
            SubscribeToRuntimeStatusMessages();
            await InitializeCodeEditorAsync();
            await LoadConnectionsAsync();
            FocusCodeEditor();
            UpdateCaretPosition();
            _ = SendAssistantMessageAsync("What can you see?");
        }
        catch (Exception ex)
        {
            _statusText.Text = $"Editor failed to start: {ex.Message}";
        }
    }

    private void SubscribeToRuntimeStatusMessages()
    {
        if (_appStatusSubscription != null)
            return;

        var eventBus = _serviceProvider.GetRequiredService<IEventBus>();
        _appStatusSubscription = eventBus.Subscribe<AppStatusMessagePublishedEvent>(ev =>
        {
            if (ev.Message.ScriptId != null && ev.Message.ScriptId != _runningScriptId)
                return Task.CompletedTask;

            Dispatcher.UIThread.Post(() => _statusText.Text = ev.Message.Text);
            return Task.CompletedTask;
        }, useStrongReferences: true);
    }

    private async Task RunCurrentScriptAsync()
    {
        _statusText.Text = "Running...";
        _resultsPanel.Children.Clear();

        if (_runningScriptRunner != null)
        {
            RenderResults([new PrototypeDump("Run blocked", ["A script is already running. Stop it before starting another run."])]);
            _statusText.Text = "Run blocked: already running";
            return;
        }

        if (_selectedSdk != ".NET 10")
        {
            RenderResults([new PrototypeDump("Unsupported SDK", [$"Prototype execution currently runs on the host SDK (.NET 10). Selected: {_selectedSdk}."])]);
            _statusText.Text = "Run blocked: unsupported SDK";
            return;
        }

        var outputs = new List<ScriptOutput>();
        var outputLock = new object();
        var outputWriter = new ActionOutputWriter<object>((output, _) =>
        {
            if (output is ScriptOutput scriptOutput)
            {
                if (ShouldSuppressScriptOutput(scriptOutput))
                    return;

                lock (outputLock)
                    outputs.Add(scriptOutput);
            }
            else if (output != null)
            {
                lock (outputLock)
                    outputs.Add(new ScriptOutput(ScriptOutputKind.Result, output.ToString()));
            }
        });

        try
        {
            var selectedConnection = GetSelectedDatabaseConnection();
            var script = CreateRuntimeScript(GetEditorText(), selectedConnection);
            _runningScriptId = script.Id;
            using var runner = _serviceProvider.GetRequiredService<IScriptRunnerFactory>().CreateRunner(script);
            _runningScriptRunner = runner;
            runner.AddOutput(outputWriter);

            var runOptions = new RunOptions();
            runOptions.SetOption(new ExternalScriptRunnerOptions
            {
                NoCache = true,
                RedirectIo = true,
                ProcessCliArgs = ["-json-msg"]
            });

            var runResult = await runner.RunScriptAsync(runOptions);

            ScriptOutput[] captured;
            lock (outputLock)
                captured = outputs.ToArray();

            RenderScriptOutputs(captured, runResult);
            _statusText.Text = runResult.IsScriptCompletedSuccessfully
                ? $"Ready ({_selectedKind}, {_selectedOptimize}, ran at {DateTime.Now:T})"
                : "Run failed";
        }
        catch (Exception ex)
        {
            RenderResults([new PrototypeDump("Runtime error", [ex.ToString()])]);
            _statusText.Text = "Run failed";
        }
        finally
        {
            _runningScriptRunner?.RemoveOutput(outputWriter);
            _runningScriptRunner = null;
            _runningScriptId = null;
        }
    }

    private static bool ShouldSuppressScriptOutput(ScriptOutput output)
    {
        if (output.Kind != ScriptOutputKind.Sql || string.IsNullOrWhiteSpace(output.Body))
            return false;

        return output.Body.Contains("CoreEventId.", StringComparison.Ordinal)
               || output.Body.Contains("Microsoft.EntityFrameworkCore.Model", StringComparison.Ordinal);
    }

    private async Task StopCurrentScriptAsync()
    {
        if (_runningScriptRunner == null)
        {
            _statusText.Text = "No script is running";
            return;
        }

        await _runningScriptRunner.StopScriptAsync();
        _statusText.Text = "Stop requested";
    }

    private NetPad.Scripts.Script CreateRuntimeScript(string code, DatabaseConnection? selectedConnection)
    {
        if (selectedConnection != null)
            code = AddConnectionCompatibilityMembers(code);

        var config = new ScriptConfig(
            ScriptKind.Program,
            DotNetFrameworkVersion.DotNet10,
            ScriptConfigDefaults.DefaultNamespaces,
            optimizationLevel: _selectedOptimize == "- Release"
                ? Microsoft.CodeAnalysis.OptimizationLevel.Release
                : Microsoft.CodeAnalysis.OptimizationLevel.Debug);

        var script = new NetPad.Scripts.Script(Guid.NewGuid(), _scriptTabs[_activeTabIndex].Name, config, code);
        script.SetDataConnection(selectedConnection);
        return script;
    }

    private static string AddConnectionCompatibilityMembers(string code)
    {
        return code + Environment.NewLine + """

               public partial class Program
               {
                   public static string? ConnectionString => DataContext.Database.GetConnectionString();
               }
               """;
    }

    private void RenderScriptOutputs(IReadOnlyList<ScriptOutput> outputs, RunResult runResult)
    {
        var dumps = outputs
            .Select(output => new PrototypeDump(GetScriptOutputTitle(output), GetScriptOutputRows(output)))
            .ToList();

        if (dumps.Count == 0)
        {
            dumps.Add(new PrototypeDump(
                runResult.IsScriptCompletedSuccessfully ? "Completed" : "No output",
                [runResult.ToString()]));
        }

        RenderResults(dumps);
    }

    private static string GetScriptOutputTitle(ScriptOutput output)
    {
        return output.Kind switch
        {
            ScriptOutputKind.Error => "Error",
            ScriptOutputKind.Sql => "SQL",
            _ => "Results"
        };
    }

    private static IReadOnlyList<string> GetScriptOutputRows(ScriptOutput output)
    {
        if (string.IsNullOrWhiteSpace(output.Body))
            return ["null"];

        if (output.Format == ScriptOutputFormat.Json)
        {
            try
            {
                using var document = System.Text.Json.JsonDocument.Parse(output.Body);
                return [System.Text.Json.JsonSerializer.Serialize(document.RootElement, new System.Text.Json.JsonSerializerOptions { WriteIndented = true })];
            }
            catch
            {
                // Fall through to raw text if the runtime returned non-JSON text.
            }
        }

        return SplitLines(output.Body);
    }

    private DatabaseConnection? GetSelectedDatabaseConnection()
    {
        if (_selectedConnection == "None")
            return null;

        return _dataConnections
            .OfType<DatabaseConnection>()
            .FirstOrDefault(x => x.Name.Equals(_selectedConnection, StringComparison.OrdinalIgnoreCase));
    }

    private void RenderResults(IReadOnlyList<PrototypeDump> results)
    {
        _resultsPanel.Children.Clear();

        if (results.Count == 0)
        {
            _resultsPanel.Children.Add(ResultBlock("No output", ["The script completed without producing output."]));
            return;
        }

        foreach (var result in results)
        {
            _resultsPanel.Children.Add(ResultBlock(result.Title, result.Rows));
        }
    }

    private static string[] SplitLines(string text)
    {
        return text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    private sealed class ScriptTab(string name, string text)
    {
        public string Name { get; } = name;

        public string Text { get; set; } = text;
    }

    private sealed record PrototypeDump(string Title, IReadOnlyList<string> Rows);

    private static PrototypeDump ToDump(object? value, string? title)
    {
        var rows = FormatRows(value).ToArray();
        var resolvedTitle = string.IsNullOrWhiteSpace(title)
            ? value?.GetType().GetFriendlyName() ?? "null"
            : title;

        return new PrototypeDump(resolvedTitle, rows.Length == 0 ? ["null"] : rows);
    }

    private static IEnumerable<string> FormatRows(object? value)
    {
        if (value is null)
        {
            yield return "null";
            yield break;
        }

        if (value is string text)
        {
            yield return text;
            yield break;
        }

        if (value is IEnumerable enumerable)
        {
            var index = 0;
            foreach (var item in enumerable)
            {
                yield return FormatItem(item, index++);
            }

            if (index == 0)
                yield return "(empty)";

            yield break;
        }

        yield return value.ToString() ?? string.Empty;
    }

    private static string FormatItem(object? item, int index)
    {
        if (item is null)
            return $"{index}: null";

        var keyProperty = item.GetType().GetProperty("Key");
        if (keyProperty?.GetValue(item) is { } key && item is IEnumerable group)
        {
            var values = group.Cast<object?>().Select(x => x?.ToString() ?? "null");
            return $"Key = {key}  {string.Join(", ", values)}";
        }

        return item.ToString() ?? string.Empty;
    }
}

sealed record SqlServerConnectionInput(
    string Name,
    string Host,
    string? Port,
    string? DatabaseName,
    bool UseSqlAuthentication,
    string? UserId,
    string? Password,
    string? ConnectionStringAugment);

sealed class SqlServerConnectionDialog : Window
{
    private readonly TextBox _name = Input("Local SQL Server");
    private readonly TextBox _host = Input("localhost");
    private readonly TextBox _port = Input("1433");
    private readonly TextBox _database = Input();
    private readonly ComboBox _authMode = new()
    {
        ItemsSource = new[] { "SQL Server Authentication", "Integrated Authentication" },
        SelectedIndex = 0,
        Height = 30,
        MinHeight = 0,
        FontSize = 13,
        Padding = new Thickness(8, 2)
    };
    private readonly TextBox _user = Input();
    private readonly TextBox _password = Input();
    private readonly TextBox _augment = Input();
    private readonly TextBlock _status = new()
    {
        Text = "SQL Server Authentication is the safest cross-platform default.",
        Foreground = Brush.Parse("#5c6670"),
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap
    };
    private readonly Button _test = DialogButton("Test Connection", 130);
    private readonly Button _save = DialogButton("Save", 78);
    private readonly Func<SqlServerConnectionInput, Task<string>> _testConnectionAsync;
    private readonly Func<SqlServerConnectionInput, Task<string>> _saveConnectionAsync;

    private string? _savedConnectionName;
    private bool _isBusy;

    private SqlServerConnectionDialog(
        Func<SqlServerConnectionInput, Task<string>> testConnectionAsync,
        Func<SqlServerConnectionInput, Task<string>> saveConnectionAsync)
    {
        _testConnectionAsync = testConnectionAsync;
        _saveConnectionAsync = saveConnectionAsync;
        Title = "Add SQL Server Connection";
        Width = 540;
        Height = 620;
        MinWidth = 500;
        MinHeight = 560;
        Background = Brushes.White;

        _password.PasswordChar = '*';
        _augment.PlaceholderText = "Optional; default adds TrustServerCertificate=True";

        _name.TextChanged += (_, _) => UpdateValidation();
        _host.TextChanged += (_, _) => UpdateValidation();
        _user.TextChanged += (_, _) => UpdateValidation();
        _authMode.SelectionChanged += (_, _) => UpdateValidation();

        Content = new Border
        {
            Padding = new Thickness(20),
            Child = new Grid
            {
                RowDefinitions =
                {
                    new RowDefinition(GridLength.Star),
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(GridLength.Auto)
                },
                Children =
                {
                    new ScrollViewer
                    {
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        Content = BuildForm()
                    },
                    BuildStatus(),
                    BuildButtons()
                }
            }
        };

        UpdateValidation();
    }

    public static async Task<string?> ShowAsync(
        Window owner,
        Func<SqlServerConnectionInput, Task<string>> testConnectionAsync,
        Func<SqlServerConnectionInput, Task<string>> saveConnectionAsync)
    {
        var dialog = new SqlServerConnectionDialog(testConnectionAsync, saveConnectionAsync);
        await dialog.ShowDialog(owner);
        return dialog._savedConnectionName;
    }

    private Control BuildForm()
    {
        return new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Label("Name"),
                _name,
                Label("Host / Server"),
                _host,
                Label("Port"),
                _port,
                Label("Database"),
                _database,
                Label("Authentication"),
                _authMode,
                Label("User ID"),
                _user,
                Label("Password"),
                _password,
                Label("Connection string augment"),
                _augment
            }
        };
    }

    private Control BuildStatus()
    {
        var border = new Border
        {
            BorderBrush = Brush.Parse("#d8dee6"),
            BorderThickness = new Thickness(1),
            Background = Brush.Parse("#f7f9fb"),
            Padding = new Thickness(10, 8),
            Margin = new Thickness(0, 12, 0, 0),
            Child = _status
        };
        Grid.SetRow(border, 1);
        return border;
    }

    private Control BuildButtons()
    {
        var cancel = new Button
        {
            Content = "Cancel",
            Width = 78,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        cancel.Click += (_, _) => Close();

        _test.Click += (_, _) => _ = TestConnectionAsync();
        _save.Click += (_, _) => _ = SaveConnectionAsync();

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0),
            Children = { _test, cancel, _save }
        };
        Grid.SetRow(buttons, 2);
        return buttons;
    }

    private async Task TestConnectionAsync()
    {
        if (_isBusy || !TryBuildInput(out var input))
            return;

        _isBusy = true;
        _test.IsEnabled = false;
        _save.IsEnabled = false;
        _status.Foreground = Brush.Parse("#5c6670");
        _status.Text = "Testing SQL Server connection...";

        try
        {
            var message = await _testConnectionAsync(input);
            _status.Foreground = message.Contains("success", StringComparison.OrdinalIgnoreCase)
                ? Brush.Parse("#0b7d32")
                : Brush.Parse("#9a3412");
            _status.Text = message;
        }
        catch (Exception ex)
        {
            _status.Foreground = Brush.Parse("#b42318");
            _status.Text = ex.Message;
        }
        finally
        {
            _isBusy = false;
            _test.IsEnabled = true;
            _save.IsEnabled = true;
        }
    }

    private async Task SaveConnectionAsync()
    {
        if (_isBusy || !TryBuildInput(out var input))
            return;

        _isBusy = true;
        _test.IsEnabled = false;
        _save.IsEnabled = false;
        _status.Foreground = Brush.Parse("#5c6670");
        _status.Text = "Saving SQL Server connection...";

        try
        {
            _savedConnectionName = await _saveConnectionAsync(input);
            Close();
        }
        catch (Exception ex)
        {
            _status.Foreground = Brush.Parse("#b42318");
            _status.Text = "Save failed: " + ex.Message;
        }
        finally
        {
            _isBusy = false;
            _test.IsEnabled = true;
            _save.IsEnabled = true;
        }
    }

    private bool TryBuildInput(out SqlServerConnectionInput input)
    {
        input = default!;
        var useSqlAuthentication = _authMode.SelectedIndex == 0;

        if (string.IsNullOrWhiteSpace(_name.Text))
        {
            SetValidationMessage("Name is required.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(_host.Text))
        {
            SetValidationMessage("Host / Server is required.");
            return false;
        }

        if (useSqlAuthentication && string.IsNullOrWhiteSpace(_user.Text))
        {
            SetValidationMessage("User ID is required for SQL Server Authentication.");
            return false;
        }

        input = new SqlServerConnectionInput(
            _name.Text.Trim(),
            _host.Text.Trim(),
            _port.Text?.Trim(),
            _database.Text?.Trim(),
            useSqlAuthentication,
            useSqlAuthentication ? _user.Text?.Trim() : null,
            useSqlAuthentication ? _password.Text : null,
            _augment.Text?.Trim());
        return true;
    }

    private void UpdateValidation()
    {
        var useSqlAuthentication = _authMode.SelectedIndex == 0;
        _user.IsEnabled = useSqlAuthentication;
        _password.IsEnabled = useSqlAuthentication;

        _save.IsEnabled = !_isBusy;
        _test.IsEnabled = !_isBusy;

        if (!_isBusy)
        {
            _status.Foreground = Brush.Parse("#5c6670");
            _status.Text = useSqlAuthentication
                ? "SQL Server Authentication will save the password protected by NetPad's connection store."
                : "Integrated Authentication uses Integrated Security=True. On macOS/Linux this depends on your SQL Server environment.";
        }
    }

    private void SetValidationMessage(string message)
    {
        _status.Foreground = Brush.Parse("#9a3412");
        _status.Text = message;
    }

    private static TextBlock Label(string text)
    {
        return new TextBlock
        {
            Text = text,
            Foreground = Brush.Parse("#5c6670"),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold
        };
    }

    private static TextBox Input(string? text = null)
    {
        return new TextBox
        {
            Text = text,
            Height = 26,
            MinHeight = 0,
            FontSize = 13,
            Padding = new Thickness(8, 2)
        };
    }

    private static Button DialogButton(string text, double width)
    {
        return new Button
        {
            Content = text,
            Width = width,
            Height = 32,
            MinHeight = 0,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
    }
}

file static class PrototypeTypeExtensions
{
    public static string GetFriendlyName(this Type type)
    {
        if (!type.IsGenericType)
            return type.Name;

        var name = type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)];
        var arguments = string.Join(", ", type.GetGenericArguments().Select(GetFriendlyName));
        return $"{name}<{arguments}>";
    }
}
