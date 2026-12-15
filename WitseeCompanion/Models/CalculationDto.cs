namespace WitseeCompanion.Models;

public class CalculationDto
{
    public int id { get; set; }
    public string userId { get; set; }
    public int bowlingSessionId { get; set; }
    public object sensorId { get; set; }
    public object userBallId { get; set; }
    public object ballId { get; set; }
    public int throwNumber { get; set; }
    public double releaseRpm { get; set; }
    public double ballReleaseSpeedMs { get; set; }
    public double ballAverageSpeedMs { get; set; }
    public double axisRotate { get; set; }
    public double axisTilt { get; set; }
    public object loft { get; set; }
    public object releaseAngle { get; set; }
    public object totalBounce { get; set; }
    public object swingHeight { get; set; }
    public object releaseHeight { get; set; }
    public object skidDistance { get; set; }
    public object hookDistance { get; set; }
    public object rollDistance { get; set; }
    public object skidRevChange { get; set; }
    public object hookRevChange { get; set; }
    public object papRightMm { get; set; }
    public object papDownMm { get; set; }
    public object papHorizontalMm { get; set; }
    public object papVerticalMm { get; set; }
    public object endBounce { get; set; }
    public object releasePoint { get; set; }
    public object impactPoint { get; set; }
    public object firstTouchDown { get; set; }
    public object secondTouchDown { get; set; }
    public object swingStartPoint { get; set; }
    public object hookStartPoint { get; set; }
    public object hookEndPoint { get; set; }
    public string sensorHole { get; set; }
    public string sensorName { get; set; }
    public object userBallName { get; set; }
    public double approachLength { get; set; }
    public object createdAt { get; set; }
    public object throwMadeAt { get; set; }
}
