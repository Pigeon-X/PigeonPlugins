namespace EdgeStitch.Core;

internal static class LandingSearch
{
    // Y is in pixels. Floor candidates are whole tile tops under the player's feet.
    public static (int Inset, float Y) Choose(float sourceY, int height, int preferredInset,
        bool grounded, int range, Func<int, float, bool> clear, Func<int, float, bool> supported)
    {
        int first = Math.Clamp(preferredInset, 1, 2);
        int second = 3 - first;
        if (grounded)
        {
            int radius = Math.Clamp(range, 10, 20);
            float feet = (sourceY + height) / 16f;
            int above = (int)MathF.Floor(feet);
            int below = above + 1;
            // Visit both sides in increasing distance. Prefer the higher floor on ties.
            for (int i = 0; i <= 2 * radius; i++)
            {
                int floor = feet - above <= below - feet ? above-- : below++;
                if (MathF.Abs(feet - floor) > radius) break;
                float y = floor * 16f - height;
                if (supported(first, y) && clear(first, y)) return (first, y);
                if (supported(second, y) && clear(second, y)) return (second, y);
            }
        }
        // An obstruction cannot veto the transfer. Try the other inset at the same Y first.
        if (!clear(first, sourceY) && clear(second, sourceY)) return (second, sourceY);
        return (first, sourceY);
    }
}
