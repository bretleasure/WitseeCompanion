using System.ComponentModel.DataAnnotations.Schema;

namespace WitseeCompanion.Web.Data;

public sealed class SetupState
{
    public const int SingletonId = 1;

    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; init; } = SingletonId;
}
