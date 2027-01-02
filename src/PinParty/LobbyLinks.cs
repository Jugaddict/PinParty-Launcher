using System.Windows.Forms;
using Microsoft.Win32;

namespace PinParty
{
    /// <summary>Tells Windows, for this user only, that the lobby's Connect button opens PinParty.</summary>
    static class LobbyLinks
    {
        const string Key = @"Software\Classes\pinparty";

        /// <summary>Runs at every start, because the player may have moved the folder.</summary>
        public static void Register()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Key))
            {
                key.SetValue(null, "URL:PinParty");
                key.SetValue("URL Protocol", "");
                using (var command = key.CreateSubKey(@"shell\open\command"))
                    command.SetValue(null, "\"" + Application.ExecutablePath + "\" \"%1\"");
            }
        }
        public static void Remove() => Registry.CurrentUser.DeleteSubKeyTree(Key, false);
    }
}
