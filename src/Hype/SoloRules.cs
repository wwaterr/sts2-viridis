
namespace Viridis.Hype;

internal static class SoloRules
{
    internal static int Exchange(int viewers, bool upgraded) => viewers + (upgraded ? 3 : 0);

    // Claim before invoking card selection or drawing. Nested notifications share the same gate.
    internal static bool Claim(ref int previous, int turn)
    {
        if (previous == turn) return false;
        previous = turn;
        return true;
    }
}
