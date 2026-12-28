using System.ComponentModel.DataAnnotations;

namespace WitseeCompanion.Web.Coach;

public sealed class CoachOptions
{
    private string? goals;
    private string? customPrompt = CoachPrompt.Default;

    public bool Enabled { get; internal init; }
    public bool IncludeProfile { get; set; }
    public bool SummariesOnly { get; set; }

    [Required, RegularExpression("Any|ChatGPT|Gemini", ErrorMessage = "Choose Any, ChatGPT or Gemini.")]
    public string PreferredChat { get; set; } = "Any";

    [Range(0, 20)]
    public int PreviousSessionCount { get; set; } = 5;

    public bool IncludeBaseline { get; set; } = true;
    public bool CompareBalls { get; set; } = true;

    [StringLength(80)]
    public string? Handedness { get; set; }

    [StringLength(80)]
    public string? DeliveryStyle { get; set; }

    [StringLength(80)]
    public string? Experience { get; set; }

    [StringLength(1000)]
    public string? Goals
    {
        get => goals;
        set => goals = CoachPrompt.NormalizeText(value);
    }

    public bool IncludeCurrentNotes { get; set; } = true;
    public bool IncludePreviousNotes { get; set; }
    public bool IncludePreviousFeedback { get; set; } = true;

    [Range(0, 10)]
    public int PreviousReviewCount { get; set; } = 3;

    [StringLength(8000)]
    public string? CustomPrompt
    {
        get => customPrompt;
        set => customPrompt = CoachPrompt.NormalizeText(value);
    }

    public (string Name, string Url)? ChatShortcut => PreferredChat switch
    {
        "ChatGPT" => ("ChatGPT", "https://chatgpt.com/"),
        "Gemini" => ("Gemini", "https://gemini.google.com/"),
        _ => null
    };
}
