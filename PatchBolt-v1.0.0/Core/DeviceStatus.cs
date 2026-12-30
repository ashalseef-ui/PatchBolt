// Single source of truth for device and task status strings stored in SQLite and displayed in the UI.
static class DeviceStatus
{
    public const string
        New = "New",
        Compliant = "Compliant",
        MissingPatches = "Missing patches",
        RebootPending = "Reboot pending",
        DeployedRescan = "Deployed, rescan",
        Incomplete = "Incomplete",
        Failed = "Failed",
        FailedRebootPending = "Failed, reboot pending",
        Unreachable = "Unreachable";
}
