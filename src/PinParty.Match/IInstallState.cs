using System.Collections.Generic;

namespace PinParty.Match {
    /// <summary>What PinParty.Core knows about this PC. Implemented by PinParty.Core.</summary>
    public interface IInstallState {
        string AppVersion { get; }
        /// <summary>Verified folder of "nights" or "deluxe", or null when it is not installed.</summary>
        string GameFolder(string edition);
        /// <summary>Component id to version, only for components whose files were verified.</summary>
        IDictionary<string, string> Components(string edition);
    }
}
