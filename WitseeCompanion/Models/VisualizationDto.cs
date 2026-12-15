namespace WitseeCompanion.Models;

public class VisualizationDto
{
    public int id { get; set; }
    public string userId { get; set; }
    public int bowlingSessionId { get; set; }
    public object sensorId { get; set; }
    public object userBallId { get; set; }
    public object ballId { get; set; }
    public object calculationsOutputId { get; set; }
    public VisualizationData[] values { get; set; }
    public int throwNumber { get; set; }
    public string sensorHole { get; set; }
    public string sensorName { get; set; }
    public object userBallName { get; set; }
    public object createdAt { get; set; }
}

public class VisualizationData
{
    public double positionX { get; set; }
    public double positionY { get; set; }
    public double positionZ { get; set; }
    public double gyroLaneX { get; set; }
    public double gyroLaneY { get; set; }
    public double gyroLaneZ { get; set; }
    public double time { get; set; }
    public double quaternionX { get; set; }
    public double quaternionY { get; set; }
    public double quaternionZ { get; set; }
    public double quaternionW { get; set; }
}

