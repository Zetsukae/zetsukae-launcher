using Tmds.DBus.Protocol;

namespace Zetsukae.Launcher;

// On Linux the tray icon needs a StatusNotifierWatcher on the session bus. Plain GNOME has none,
// and a hidden window with no icon looks like the launcher quit, so it is minimized there instead.
public static class Tray
{
    public static bool Works()
    {
        if (!OperatingSystem.IsLinux())
            return true;
        try
        {
            Task<bool> asked = Watched();
            return asked.Wait(TimeSpan.FromSeconds(1)) && asked.Result;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static async Task<bool> Watched()
    {
        string? address = Address.Session;
        if (string.IsNullOrEmpty(address))
            return false;
        using var connection = new Connection(address);
        await connection.ConnectAsync().ConfigureAwait(false);
        MessageBuffer message;
        using (MessageWriter writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(
                destination: "org.freedesktop.DBus",
                path: "/org/freedesktop/DBus",
                @interface: "org.freedesktop.DBus",
                member: "NameHasOwner",
                signature: "s");
            writer.WriteString("org.kde.StatusNotifierWatcher");
            message = writer.CreateMessage();
        }
        return await connection.CallMethodAsync(message,
            static (Message reply, object? _) => reply.GetBodyReader().ReadBool(), null).ConfigureAwait(false);
    }
}
