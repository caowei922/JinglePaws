using System.Threading;

namespace AssetBuilder;

/// <summary>Dispatches to the individual asset renderers.</summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "hero")
        {
            RenderHero.Run(args[1..]);
            return 0;
        }
        RenderAssets.Run(args);
        return 0;
    }
}
