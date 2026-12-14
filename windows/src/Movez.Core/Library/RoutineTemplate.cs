using System.Text.Json;

namespace Movez.Core.Library;

/// <summary>One block inside a routine template: a movement id and the seconds allotted to it.</summary>
public sealed record TemplateBlock(string MovementId, int Seconds, string? Note)
{
    internal static TemplateBlock Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        var movementId = container.String("movement_id");
        var seconds = container.Int("seconds");
        var note = container.StringIfPresent("note");
        return new TemplateBlock(movementId, seconds, note);
    }
}

/// <summary>A worked full-break example from the library (R1…R9).</summary>
public sealed record RoutineTemplate
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Focus { get; init; }
    public required int TargetSeconds { get; init; }
    public required int SumOfBlocks { get; init; }
    public required ValueList<TemplateBlock> Blocks { get; init; }

    internal static RoutineTemplate Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        return new RoutineTemplate
        {
            Id = container.String("id"),
            Name = container.String("name"),
            Focus = container.String("focus"),
            TargetSeconds = container.Int("target_seconds"),
            SumOfBlocks = container.Int("sum_of_blocks"),
            Blocks = container.Array("blocks", TemplateBlock.Decode),
        };
    }
}

/// <summary>A worked micro-break example from the library (M1…M8).</summary>
public sealed record MicroRoutineTemplate
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int TargetSeconds { get; init; }
    public required int SumOfBlocks { get; init; }
    public required ValueList<TemplateBlock> Blocks { get; init; }

    internal static MicroRoutineTemplate Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        return new MicroRoutineTemplate
        {
            Id = container.String("id"),
            Name = container.String("name"),
            TargetSeconds = container.Int("target_seconds"),
            SumOfBlocks = container.Int("sum_of_blocks"),
            Blocks = container.Array("blocks", TemplateBlock.Decode),
        };
    }
}
