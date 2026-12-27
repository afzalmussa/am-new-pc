namespace AMNewPC.Core.Programs;

public enum ProgramKind
{
    /// <summary>Something the person chose to install and might want again, such as a browser or Office.</summary>
    App,

    /// <summary>Parts other programs need, such as Visual C++ or .NET. These come back when the programs that need them are installed.</summary>
    BehindTheScenes,

    /// <summary>Drivers and tools for the PC's own parts, such as graphics, sound or the touchpad. The new PC needs its own.</summary>
    Driver,
}

public sealed record InstalledProgram(string Name, string? Publisher, string? Version, ProgramKind Kind)
{
    /// <summary>For the account the program was installed for, rather than everyone on the PC.</summary>
    public bool JustThisAccount { get; init; }
}

/// <summary>Lists the programs installed on this PC. Only reads.</summary>
public interface IInstalledPrograms
{
    IReadOnlyList<InstalledProgram> Read();
}
