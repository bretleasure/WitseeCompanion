namespace WitseeCompanion.Models;

public class SessionDto
{
    public int id { get; set; }
    public string name { get; set; }
    public string type { get; set; }
    public object oilPatternPresetId { get; set; }
    public double oilPatternLength { get; set; }
    public double approachLength { get; set; }
    public object createdAt { get; set; }
    public object endedAt { get; set; }
    public object feedback { get; set; }
    public int throwsCount { get; set; }
    public int[] sensorsIds { get; set; }
    public int[] userBallsIds { get; set; }
    public int[] ballsIds { get; set; }
}