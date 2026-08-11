using UnityEditor;

namespace PearlGem.MapBaker
{
    public static class MapBakerPackageExporter
    {
        public static void ExportUnityPackage()
        {
            AssetDatabase.ExportPackage(
                "Assets/PearlGemMapBakerExport",
                "Exports/PearlGemMapBakerExport.unitypackage",
                ExportPackageOptions.Recurse);
        }
    }
}
