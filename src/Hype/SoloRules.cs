using MegaCrit.Sts2.Core.ValueProps;

namespace Viridis.Hype;

internal static class SoloRules
{
    internal static bool IsAttackHit(ValueProp props, int stacks, bool resolved) =>
        stacks > 0 && resolved && (props & (ValueProp.Move | ValueProp.Unblockable | ValueProp.Unpowered)) == ValueProp.Move;

    internal static int Exchange(int viewers, bool upgraded) => viewers + (upgraded ? 3 : 0);

    // Claim before invoking card selection or drawing. Nested notifications share the same gate.
    internal static bool Claim(ref int previous, int turn)
    {
        if (previous == turn) return false;
        previous = turn;
        return true;
    }
}
