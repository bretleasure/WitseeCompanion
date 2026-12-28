namespace WitseeCompanion.Web.Data;

public sealed class CoachPreference
{
    public required string UserId { get; init; }
    public bool Enabled { get; set; }
    public bool IncludeProfile { get; set; }
    public bool SummariesOnly { get; set; }
    public required string PreferredChat { get; set; }
    public int PreviousSessionCount { get; set; }
    public bool IncludeBaseline { get; set; }
    public bool CompareBalls { get; set; }
    public string? Handedness { get; set; }
    public string? DeliveryStyle { get; set; }
    public string? Experience { get; set; }
    public string? Goals { get; set; }
    public bool IncludeCurrentNotes { get; set; }
    public bool IncludePreviousNotes { get; set; }
    public bool IncludePreviousFeedback { get; set; }
    public int PreviousReviewCount { get; set; }
    public string? CustomPrompt { get; set; }
}
