namespace McpAiConsole.Config;

public sealed class AutomationOptions
{
    public int MaxSteps { get; init; } = 12;

    public int DomMaxItems { get; init; } = 600;
    public bool DomIncludeHidden { get; init; } = true;

    public int DefaultToolTimeoutMs { get; init; } = 90000;
    public int ClickTimeoutMs { get; init; } = 90000;
    public int WaitForVisibleMs { get; init; } = 8000;

    public int MinNavigateIntervalMs { get; init; } = 4000;

    public string[] ConsentKeywords { get; init; } =
    {
        "Accept all","Agree","I agree","Allow all",
        "Reject all","Manage options","Only necessary",
        "Принять всё","Согласен","Соглашаюсь","Отклонить все","Только необходимые",
        "Priimti viska","Priimti viską","Atmesti viska","Atmesti viską","Daugiau parinkciu","Daugiau parinkčių"
    };
}