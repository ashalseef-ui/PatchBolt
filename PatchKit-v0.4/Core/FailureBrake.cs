// Stops a rollout from reaching more PCs once installs have failed on several.
sealed class FailureBrake
{
    public readonly int Limit;
    int failures;
    public FailureBrake(int limit) => Limit = limit;
    public bool Tripped => Volatile.Read(ref failures) >= Limit;
    // True only for the failure that trips the brake, so it is announced once
    public bool Record() => Interlocked.Increment(ref failures) == Limit;
}
