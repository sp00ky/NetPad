namespace NetPad.Apps.AI;

public sealed record ModelSettings(
    string ProviderId,
    string Model,
    Uri? BaseUrl = null,
    double Temperature = 0.2,
    int? MaxOutputTokens = null)
{
    public static ModelSettings Default { get; } = new("fake", "fake-script-assistant");
}
