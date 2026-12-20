using UnityEditor;

namespace MapEditor
{
    public static class CanonicalRmbBackfillMenu
    {
        [MenuItem("Daggerfall Tools/Canonical RMB Backfill/Generate Missing Canonical RMBs")]
        public static void GenerateMissingCanonicalRmb()
        {
            GenerateLocationsWindow.RunCanonicalRmbBackfill();
        }
    }
}
