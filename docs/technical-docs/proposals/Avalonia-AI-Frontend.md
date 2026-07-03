# Avalonia AI Frontend Proposal

## Decision

Build the new non-web desktop frontend with Avalonia, and add AI capabilities behind a .NET service layer that is independent of the UI framework and model vendor.

This keeps NetPad's existing strengths: script execution, data connections, package/reference handling, OmniSharp integration, and the MCP work. The new frontend should consume those capabilities through application services instead of reimplementing runtime behavior.

## Goals

- Provide a cross-platform desktop UI for Windows, macOS, and Linux without Electron, Tauri, or a packaged web frontend.
- Add model-provider support for OpenAI, Anthropic, and future providers through one internal abstraction.
- Let AI operate on NetPad concepts: scripts, editor selections, diagnostics, execution results, packages, references, and data connections.
- Keep API keys, local settings, model routing, and tool approvals in .NET-owned application services.
- Make AI useful inside the script workflow, not just as a detached chat panel.
- Preserve the existing NetPad/LINQPad-style desktop workflow and visual structure.

## Non-Goals

- Do not replace `NetPad.Runtime`, `NetPad.Apps.Common`, or `NetPad.Apps.ScriptHost`.
- Do not make the first version depend on cloud-only assumptions. Local and custom OpenAI-compatible endpoints should remain possible.
- Do not route normal UI actions through AI infrastructure.
- Do not attempt behavioral feature parity with the existing Aurelia UI in the first slice.

## Proposed Projects

```text
src/
+-- Apps/
|   +-- NetPad.Apps.Avalonia
|   +-- NetPad.Apps.AI
+-- Tests/
|   +-- NetPad.Apps.Avalonia.Tests
|   +-- NetPad.Apps.AI.Tests
```

`NetPad.Apps.Avalonia` is the desktop UI. It owns windows, layout, view models, keyboard commands, native dialogs, and desktop packaging.

`NetPad.Apps.AI` is the provider-neutral AI application layer. It owns conversations, provider adapters, tool orchestration, prompt context assembly, streaming responses, settings, key lookup, and approval policy.

Keep these separate so future shells or the existing web UI can reuse AI capabilities without taking a dependency on Avalonia.

## Dependency Direction

```text
NetPad.Apps.Avalonia
  -> NetPad.Apps.AI
  -> NetPad.Apps.Common
  -> NetPad.Runtime

NetPad.Apps.AI
  -> provider SDKs or HTTP clients
  -> tool adapters over existing NetPad application services
```

The UI should not call OpenAI, Anthropic, or other model APIs directly. It should call `IAssistantSessionService` or equivalent application services in `NetPad.Apps.AI`.

## AI Service Shape

Start with small contracts that describe NetPad behavior, not provider behavior.

```csharp
public interface IAssistantSessionService
{
    IAsyncEnumerable<AssistantEvent> SendAsync(
        AssistantRequest request,
        CancellationToken cancellationToken);
}

public interface IModelProvider
{
    string Id { get; }
    IAsyncEnumerable<ModelEvent> CompleteAsync(
        ModelRequest request,
        CancellationToken cancellationToken);
}

public interface IAITool
{
    string Name { get; }
    ToolDescriptor Descriptor { get; }
    Task<ToolResult> InvokeAsync(
        ToolInvocation invocation,
        CancellationToken cancellationToken);
}
```

Provider adapters translate NetPad's internal `ModelRequest` into vendor-specific APIs. Tool adapters translate model tool calls into existing NetPad operations.

## Initial Providers

- `OpenAIModelProvider`
- `AnthropicModelProvider`
- `OpenAICompatibleModelProvider`

The OpenAI-compatible provider matters because it covers many local and self-hosted model servers without adding a separate adapter for each one.

## Initial Tools

- `get_active_script`: Returns the current script, metadata, target SDK, namespaces, packages, references, and selected text.
- `update_active_script`: Applies a proposed full-file replacement or structured patch after user approval.
- `run_active_script`: Runs the current script through existing execution services and streams status/output back to the assistant session.
- `get_script_diagnostics`: Returns compile and language-service diagnostics for the active script.
- `get_execution_result`: Returns recent output, errors, and rendered result metadata.
- `search_scripts`: Finds saved scripts by title, tags, or content.
- `get_data_connections`: Lists available data connections without exposing secrets.
- `describe_database`: Returns schema information for an approved connection.

These should be implemented as first-party tools even if their external descriptions later map cleanly to MCP tools.

## Relationship To MCP

`NetPad.Apps.Mcp` already exposes NetPad capabilities to external assistants. The new AI layer should reuse its thinking where practical, but should not force the desktop UI to talk to NetPad through an MCP server process.

Recommended split:

- Keep `NetPad.Apps.Mcp` for external assistant integration.
- Put shared tool descriptors, DTOs, and execution helpers in a shared project only after duplication becomes real.
- Let `NetPad.Apps.AI` call application services directly for the in-app assistant.

This avoids unnecessary local IPC while preserving a path to align in-app tools and MCP tools later.

## Avalonia UI Surfaces

The first desktop UI should be dense and script-centered, and should visually track the current NetPad UI and the LINQPad workflow NetPad is modeled after:

- Main editor pane with tabs, command palette, and run controls.
- Results pane with output, errors, visualized values, and export actions.
- Assistant pane docked beside the editor/results split.
- Tool activity panel showing pending tool calls, approvals, inputs, and results.
- Inline diff preview for AI edits before they touch the active script.
- Model/status selector in the app chrome, backed by provider settings.

Avoid making the assistant a generic chat window. The useful path is assistant actions that can read the current script, inspect failures, propose edits, run code, and explain output.

## Visual Direction

Use `docs/images/preview.png` as the primary NetPad visual reference for the first Avalonia pass.

The UI should feel like a native implementation of the current app, not a redesign:

- Keep the left explorer/sidebar for connections and scripts.
- Keep script tabs above the editor.
- Keep run/save/tools controls near the top of the editor.
- Keep script configuration controls visible near the editor: SDK, script kind, optimization mode, connection, and references.
- Keep the editor/results vertical split as the main working surface.
- Keep results tabs such as Results, SQL, Output, and Code in familiar positions.
- Keep dense desktop spacing, compact toolbar controls, resizable panes, and status-bar feedback.
- Prefer restrained desktop styling over marketing-like cards, large empty panels, or decorative layouts.
- Add the assistant as an integrated dockable panel or tabbed pane that respects the existing workspace shape.
- Use visual compatibility as an early acceptance criterion even before full feature parity exists.

## Approval Model

AI actions need explicit trust boundaries:

- Reading current script: allowed by default.
- Reading saved scripts: prompt the first time per session or workspace.
- Running code: prompt unless the user enables a session-level allow rule.
- Editing code: always show a diff first.
- Accessing data connection schema: prompt per connection.
- Accessing secrets or connection strings: never expose raw values to models.

The approval model belongs in `NetPad.Apps.AI`, with Avalonia rendering the prompts.

## Settings

Store provider settings through existing application settings patterns where possible.

Expected settings:

- Provider type.
- Base URL for custom providers.
- Model name.
- API key reference.
- Temperature and token limits.
- Tool-use policy.
- Per-provider disabled tools.

API keys should be stored through OS-provided secure storage where possible. If the current settings stack has no secret storage abstraction, add one before saving provider keys.

## First Implementation Slice

1. Scaffold `NetPad.Apps.AI` with provider-neutral contracts, no vendor SDK dependency yet.
2. Add a fake streaming provider for tests and UI development.
3. Scaffold `NetPad.Apps.Avalonia` with a main window, editor placeholder, results placeholder, assistant pane, and settings shell.
4. Wire the assistant pane to the fake provider.
5. Add `get_active_script`, `update_active_script`, and `run_active_script` as internal tool contracts against simple test doubles.
6. Replace placeholders with existing NetPad services incrementally.
7. Add OpenAI-compatible provider support first, then OpenAI and Anthropic-specific conveniences.

This lets the UI and AI architecture harden before model-vendor details dominate the design.

## Implementation Breakdown

This section is the working implementation plan. It assumes the current prototype projects already exist:

- `src/Apps/NetPad.Apps.AI`
- `src/Apps/NetPad.Apps.Avalonia`
- `src/Tests/NetPad.Apps.AI.Tests`

The immediate goal is to replace the prototype path where Avalonia directly constructs `AssistantSessionService` with `FakeStreamingModelProvider`, and move assistant behavior behind dependency-injected application services.

### Phase 1: Shared AI Application Layer

Keep `NetPad.Apps.AI` provider-neutral and independent of Avalonia.

Add or complete these services:

- `IAssistantSessionService`: Streams assistant events for a request.
- `IAssistantWorkspaceService`: Owns conversation history, active script context, cancellation, and pending tool calls.
- `IAssistantContextBuilder`: Builds model-safe context from the active NetPad script, editor selection, framework, connection name, diagnostics, and recent output.
- `IModelProvider`: Provider abstraction already present.
- `IModelProviderRegistry`: Resolves the configured provider and model.
- `IAIToolRegistry`: Resolves tool descriptors and invocation handlers.
- `IAIToolApprovalService`: Applies approval rules before a tool is invoked.
- `IAISettingsService`: Loads/saves provider and tool-use settings.
- `IAISecretService`: Resolves API keys by key reference using NetPad's existing secret storage.

Keep model-provider DTOs internal to each provider adapter. Do not let OpenAI, Anthropic, or local endpoint DTOs leak into Avalonia.

### Phase 2: Avalonia Composition Root

Move Avalonia service setup out of `MainWindow`.

Create a small host/composition layer in `NetPad.Apps.Avalonia`, for example:

- `AvaloniaAppHost`
- `AvaloniaServiceCollectionExtensions`
- `AvaloniaUiDialogService`
- `AvaloniaWindowService`

Register the same shared services the current app relies on where practical:

- `AddCoreServices()`
- script execution model
- data connection feature and EF Core driver
- MediatR handlers from `NetPad.Apps.Common`
- AI services from `NetPad.Apps.AI`
- logging
- Avalonia-specific UI interop implementations

`MainWindow` should receive a service provider or view model from the app host. It should not construct model providers, assistant services, script runners, or repositories directly.

### Phase 3: Assistant View Model

Introduce an Avalonia-facing view model that owns UI state but delegates behavior to `NetPad.Apps.AI`.

Suggested types:

- `AssistantPaneViewModel`
- `AssistantMessageViewModel`
- `AssistantToolCallViewModel`
- `AssistantModelSelectorViewModel`
- `AssistantApprovalPromptViewModel`

The first UI pass should support:

- message list
- streaming response text
- send-on-enter and explicit send button
- cancel button while streaming
- active script context chip
- model/provider status
- tool activity list
- tool approval prompt
- error state with retry

The pane should stay docked inside the existing workspace shape. Avoid a detached generic chat window.

### Phase 4: Script Context Integration

Stop passing ad hoc tab data directly from `MainWindow`.

The context builder should read from the same source the rest of the app uses:

- active `ScriptEnvironment` when available
- active editor buffer for unsaved edits
- selected text from the Avalonia editor
- selected framework, script kind, optimization level, and data connection
- recent execution output captured through the existing output path

If the Avalonia prototype still uses local `ScriptTab` state, isolate that behind an adapter such as `IAvaloniaActiveScriptAccessor` so it can later be replaced by `ISession`/`ScriptEnvironment` without rewriting AI services.

### Phase 5: Tool Orchestration

Implement tools in small slices. Each tool should call existing NetPad services, commands, or runtime types.

First read-only tools:

- `get_active_script`
- `get_selected_text`
- `get_recent_output`
- `get_script_metadata`
- `get_data_connections` without secrets

First controlled action tools:

- `run_active_script`: Requires approval at first.
- `stop_active_script`: Allowed while a script is running.
- `update_active_script`: Always returns a proposed edit/diff first.

Later tools:

- `get_script_diagnostics`
- `search_scripts`
- `describe_database`
- `add_package_reference`
- `add_namespace`
- `save_script`

Tool events should flow through `AssistantEvent.ToolRequested`, `AssistantEvent.ToolCompleted`, and a separate approval event if needed. The model provider should never execute tools directly.

### Phase 6: Provider Support

Keep fake streaming provider as the default test provider.

Implement providers in this order:

1. `OpenAICompatibleModelProvider`
2. `OpenAIModelProvider`
3. `AnthropicModelProvider`

The OpenAI-compatible provider should support:

- base URL
- API key reference
- model name
- streaming text
- tool calls if supported by the endpoint
- clear error messages for missing keys, invalid base URLs, and unsupported streaming/tool use

Use `HttpClient` and small adapter classes unless a provider SDK demonstrably reduces complexity.

### Phase 7: Settings And Secrets

Add AI settings as a durable application setting, with API keys stored as secret values and referenced by key name.

Minimum settings:

- provider id
- model name
- base URL
- API key secret name
- temperature
- max output tokens
- enabled tools
- tool approval policy

Do not send raw connection strings, passwords, or API keys to the model. Database schema access should be approved per connection.

### Phase 8: Code Edit Flow

Treat code edits as proposals until the user applies them.

The model can produce:

- full-file replacement proposal
- selected-range replacement proposal
- structured patch proposal

Avalonia should render:

- changed file/script name
- summary
- diff preview
- apply button
- discard button

Applying an edit updates the editor buffer. Normal NetPad dirty-state and save behavior remains authoritative.

### Phase 9: Testing

Start with `NetPad.Apps.AI.Tests`.

Core tests:

- session service streams provider deltas
- workspace service preserves conversation history
- context builder includes active script text and metadata
- context builder excludes secrets
- provider registry resolves configured provider
- tool registry invokes the correct tool
- approval service blocks controlled tools
- fake provider supports deterministic streaming

Tool tests:

- `get_active_script` returns active script data
- `run_active_script` requests approval before execution
- `update_active_script` returns an edit proposal, not a direct write
- data connection tools do not expose raw connection strings

Avalonia tests can wait until UI architecture stabilizes. Prefer unit-testing view models before adding full UI automation.

### Phase 10: Acceptance Criteria

The first useful AI slice is complete when:

- Avalonia resolves assistant services through DI.
- The assistant can answer questions about the active script using current editor text.
- The assistant streams responses and can be cancelled.
- Provider settings and API key references are loaded from app-owned services.
- Missing provider settings produce a clear setup state.
- At least one read-only tool works through the tool registry.
- Running a script through AI requires approval and uses existing NetPad execution services.
- Proposed edits show a diff before changing the editor buffer.
- Tests cover the service path without requiring a real model API call.

## Main Risks

- Editor parity is the largest UI risk. Monaco is a major part of the current frontend, and Avalonia needs a credible editor component strategy before this can replace the existing UI.
- Results rendering may need a new native representation. Existing `Dump()` output is HTML-oriented, so either a native result model or an embedded viewer decision is needed.
- OmniSharp integration currently has frontend-specific Monaco providers. The Avalonia version needs a new editor-language-service bridge.
- Packaging and auto-update behavior must be reworked for Avalonia.
- Provider SDKs change quickly. Keep provider-specific code behind small adapters and test with recorded or fake responses.

## Open Questions

- Which Avalonia editor component is acceptable for C# editing quality?
- Should the first Avalonia build run side-by-side with the ASP.NET app, or host application services in-process?
- Should results initially use a native tree/grid renderer, an HTML viewer, or both?
- Should in-app AI and MCP share tool descriptors now, or wait until the first duplicated tool set exists?
- What is the minimum AI feature that justifies the new frontend: chat, script generation, error repair, or run-analysis loop?
