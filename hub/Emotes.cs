namespace WebMan.Hub;

/// <summary>
/// The only messages that can ever be sent. Free text does not exist in the
/// protocol, so chat content is limited to this fixed set of old-school
/// text emotes by construction.
/// </summary>
public static class Emotes
{
    public static readonly HashSet<string> All = new(StringComparer.Ordinal)
    {
        ":)", ":(", ":D", ";)", ":P", ":p", ":o", ":O", ":/", ":|",
        ":@", "<3", "</3", ":'(", ":*", ":3", "^_^", "-_-", "xD", ":S", ":c", ":$",
    };

    public static readonly string[] Palette = All.ToArray();
}
