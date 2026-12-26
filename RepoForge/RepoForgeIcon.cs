namespace RepoForge;

internal static class RepoForgeIcon
{
    /// <summary>The embedded multi-resolution icon, so Windows can pick the right size for title bar and taskbar.</summary>
    public static Icon Create()
    {
        using var stream = typeof(RepoForgeIcon).Assembly.GetManifestResourceStream("RepoForge.repoforge.ico");
        return stream is null ? SystemIcons.Application : new Icon(stream);
    }
}
