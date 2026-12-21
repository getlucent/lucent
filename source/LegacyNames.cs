namespace Lucent
{
    // Keep recovery and display locks compatible with older releases.
    internal static class LegacyNames
    {
        // The app window belongs to Lucent alone.
        public const string SingleInstanceMutex="Local\\Lucent.UI";
        // Locks that keep two copies from changing the screen's color or resolution at the same moment.
        public const string SoftwareColorMutex="Local\\resly.SoftwareColor";
        public const string GameVibranceMutex="Local\\Resly.GameVibrance";
        public const string CustomTrialMutex="Local\\Resly.CustomResolutionTrial";
        public const string CustomTrialEvent="Local\\Resly.CustomTrial.";
        // Headers of the small recovery files an older version may have left behind.
        public const string DesktopVibranceV2="ReslyDesktopVibrance2";
        public const string DesktopVibranceV1="ReslyDesktopVibrance1";
        public const string VibranceV1="ReslyVibrance1";
        // The settings folder and the start-with-Windows entry of earlier versions. Settings are copied across once on first start.
        public const string DataFolder="resly-next";
        public const string StartupValue="resly-next";
    }
}
