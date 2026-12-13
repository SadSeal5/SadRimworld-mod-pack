using System;
using HarmonyLib;

namespace SadSeal.Common
{
    /// <summary>
    /// Checks that a Harmony target method exists. Call it from a patch class's
    /// [HarmonyPrepare] method: if the target is missing (for example after a game
    /// update renames it), only that patch class is skipped. Without the check,
    /// Harmony throws and the module's remaining patches are not applied.
    /// </summary>
    public static class PatchTargets
    {
        public static bool HasMethod(Type type, string name)
        {
            if (type == null || string.IsNullOrEmpty(name)) return false;
            try
            {
                return AccessTools.Method(type, name) != null;
            }
            catch (AmbiguousMatchException)
            {
                // Overloaded: the method exists, so let Harmony pick the overload.
                return true;
            }
        }

        public static bool HasPropertyGetter(Type type, string name)
        {
            if (type == null || string.IsNullOrEmpty(name)) return false;
            try
            {
                return AccessTools.PropertyGetter(type, name) != null;
            }
            catch (AmbiguousMatchException)
            {
                return true;
            }
        }
    }
}
