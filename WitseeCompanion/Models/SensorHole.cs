using System.Runtime.Serialization;

namespace WitseeCompanion.Models;

public enum SensorHole
{
    [EnumMember(Value = "grip-1")]
    Grip1,

    [EnumMember(Value = "grip-2")]
    Grip2,

    [EnumMember(Value = "grip-3")]
    Grip3,

    [EnumMember(Value = "grip-4")]
    Grip4,

    [EnumMember(Value = "thumb")]
    Thumb
}
