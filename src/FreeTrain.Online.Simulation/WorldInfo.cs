namespace FreeTrain.Online.Simulation;

// What the players call the world, who made it and what it is about. ExAV saves only the
// name (World.name); the author and the description are additions of this game. It
// describes the world and is never part of its geometry, so it has no geometry revision.
public sealed record WorldInfo(string Name, string? Author = null, string? Description = null)
{
    public const int MaximumName = 128, MaximumAuthor = 128, MaximumDescription = 2000;

    // Text as a player typed it: no outer spaces, one kind of line break, absent when blank.
    public static WorldInfo Entered(string name, string? author, string? description)
    {
        static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        var info = new WorldInfo(name.Trim(), Text(author), Text(description?.Replace("\r\n", "\n").Replace('\r', '\n')));
        info.Validate();
        return info;
    }
    public void Validate()
    {
        static bool Line(string? value, int maximum) => value == null || value.Length <= maximum && !value.Any(char.IsControl);
        if (Name == null || !Line(Name, MaximumName) || !Line(Author, MaximumAuthor) ||
            Description is { Length: > MaximumDescription } || Description?.Any(c => char.IsControl(c) && c != '\n') == true)
            throw new ArgumentException("Invalid world information.");
    }
}
