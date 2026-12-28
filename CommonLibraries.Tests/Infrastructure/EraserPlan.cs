namespace CommonLibraries.Tests.Infrastructure;

/// <summary>What <see cref="TestEraser"/> does wrong, and what it was asked for.</summary>
public class EraserPlan
{
    /// <summary>The tables that it forgets.</summary>
    public HashSet<string> Forgets { get; } = [];

    /// <summary>How many times it forgets the comments, as when somebody writes one right after it has deleted them.</summary>
    public int TimesWithNewComment { get; set; }

    /// <summary>What it does once, after it has looked for all rows.</summary>
    public Func<Task>? AtTheEnd { get; set; }

    /// <summary>What it does with the files.</summary>
    public Func<Guid, Task>? Files { get; set; }

    public int Calls { get; set; }
}
