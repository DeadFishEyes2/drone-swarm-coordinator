using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Patr.Viewer
{
    /// <summary>
    /// A drone's onboard camera rendered into a texture (the "footage" shown in the UI).
    /// It sees the world and effects but not the overlays (other drones' enlarged models, beams, markers).
    /// Rendered on demand, so several feeds can share the frame budget.
    /// </summary>
    public sealed class DroneFeed
    {
        public readonly Camera Cam;
        public readonly RenderTexture Texture;

        public DroneFeed(string name, int w, int h)
        {
            GameObject g = new GameObject("Feed camera " + name);
            Cam = g.AddComponent<Camera>();
            Cam.enabled = false;
            Cam.allowHDR = true;
            Cam.clearFlags = CameraClearFlags.Skybox;
            Cam.nearClipPlane = 0.05f;
            Cam.farClipPlane = 8000f;
            Cam.cullingMask = ~((1 << ReconImager.OverlayLayer) | (1 << UiKit.UiLayer));
            Texture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture.antiAliasing = 2;
            Texture.name = "Feed " + name;
            Cam.targetTexture = Texture;
            Cam.aspect = (float)w / h;
            UniversalAdditionalCameraData data = Cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                data.renderShadows = true;
            }
        }

        public void Render(Vector3 pos, Quaternion rot, float verticalFov)
        {
            Cam.transform.SetPositionAndRotation(pos, rot);
            Cam.fieldOfView = verticalFov;
            InstancedTrees trees = Object.FindObjectOfType<InstancedTrees>();
            if (trees != null) trees.Submit(pos, Cam);
            Cam.Render();
        }

        /// <summary>Vertical field of view for a given horizontal one at this feed's aspect ratio.</summary>
        public float VerticalFov(float horizontalDeg)
        {
            float h = Mathf.Tan(horizontalDeg * 0.5f * Mathf.Deg2Rad) / Cam.aspect;
            return 2f * Mathf.Atan(h) * Mathf.Rad2Deg;
        }
    }
}
