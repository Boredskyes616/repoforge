namespace RepoForge;

internal static class RepoForgeIcon
{
    public static Icon Create()
    {
        return Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
    }
}
