internal sealed partial class Engine
{
    internal static bool RefreshMarker(Wire.Display f) => f?.action == 13 &&
        ((f.address == 2022 && f.block is 2 or 206 or 62 or 1) || (f.block == 206 && f.address == 63));
    internal static string Unique(IEnumerable<(string name,string id)> ports,string name)
    {
        var found=ports.Where(p=>string.Equals(p.name,name,StringComparison.OrdinalIgnoreCase)).ToArray();
        return found.Length==1?found[0].id:null;
    }
}
