// One place for how file sizes are written (1 GB = 1024 MB, as Windows counts)
static class Format
{
    public static string Size(long bytes) =>
        bytes >= 1023.95 * 1048576 ? $"{bytes / 1073741824.0:0.00} GB" :
        bytes >= 1048576 ? $"{bytes / 1048576.0:0.0} MB" :
        $"{bytes / 1024.0:0} KB";

    // A grid or report value; "unknown" counts updates left out of a total
    public static string Size(object value, int unknown = 0)
    {
        if (value is null or DBNull or "") return "Unknown";
        var s = Size(Convert.ToInt64(value));
        return unknown > 0 ? $"{s} + {unknown} unknown" : s;
    }
}
