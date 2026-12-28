// How many PCs a task works on at once
static class Speed
{
    public const int Most = 32;
    // Tasks that must run one at a time stay that way; others are multiplied, up to the limit
    public static int Slots(int normal, int factor) => normal <= 1 ? 1 : Math.Max(normal, Math.Min(normal * factor, Most));
}
