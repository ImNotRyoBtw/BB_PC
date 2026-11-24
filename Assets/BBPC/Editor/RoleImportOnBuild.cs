using BBPC.EditorTools;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace BBPC.EditorTools
{
    // New role packs dropped under Resources/RoleStages606 (e.g. Apk606 from the APK's resources.assets) must have their prefabs reconstructed
    // before any player build; the importer is idempotent (it skips packs whose stamp, prefabs and pivots are already valid).
    public sealed class RoleImportOnBuild : IPreprocessBuildWithReport
    {
        public int callbackOrder => -1000;
        public void OnPreprocessBuild(BuildReport report) { RecoveredRoleImporter.EnsureImported(); }
    }
}
