using System.Runtime.Serialization;

namespace WitseeCompanion.Models;

public enum BowlingSessionType
{
    [EnumMember(Value = "practice")]
    Practice,

    [EnumMember(Value = "practice-with-coach")]
    PracticeWithCoach,

    [EnumMember(Value = "match-with-friends")]
    MatchWithFriends,

    [EnumMember(Value = "tournament-match")]
    TournamentMatch,

    [EnumMember(Value = "other")]
    Other
}
