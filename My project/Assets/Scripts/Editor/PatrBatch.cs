using UnityEditor;
using UnityEditor.SceneManagement;

/// <summary>
/// Headless helpers (the project must not be open in another editor at the same time; the editor exits
/// by itself when done).
///
/// Showcase screenshots of the replay viewer (for checking the visuals or for the report):
///   Unity.exe -batchmode -projectPath "My project" -executeMethod PatrBatch.Screenshots -patrShots "C:\path\to\folder"
///
/// Synthetic, auto-labelled training set for the Recon detector (YOLO format, see Tools/CV/README.md):
///   Unity.exe -batchmode -projectPath "My project" -executeMethod PatrBatch.Dataset -patrDataset "C:\path\to\dataset" -patrCount 1000
/// </summary>
public static class PatrBatch
{
    public static void Screenshots() { PlayScene(); }

    public static void Dataset() { PlayScene(); }

    /// <summary>Screenshots of the start menu and a Hill country mission: -executeMethod PatrBatch.MenuShots -patrMenuShot "C:\path\to\folder"</summary>
    public static void MenuShots() { PlayScene(); }

    /// <summary>
    /// Scores random Recon viewpoints with the detector (CV server running) for Tools/CV/calibrate.py:
    ///   Unity.exe -batchmode -projectPath "My project" -executeMethod PatrBatch.Calibrate -patrCalibrate "Tools\CV\calibration.csv" -patrCount 300
    /// </summary>
    public static void Calibrate() { PlayScene(); }

    static void PlayScene()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        EditorApplication.EnterPlaymode();   // ReplayViewer reads its command-line arguments, does the job, then exits
    }
}
