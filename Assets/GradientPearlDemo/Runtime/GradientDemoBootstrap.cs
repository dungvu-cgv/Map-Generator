using UnityEngine;

namespace PearlGem.GradientDemo
{
    [ExecuteAlways]
    public sealed class GradientDemoBootstrap : MonoBehaviour
    {
        private void OnEnable()
        {
            EnsureCamera();
            EnsureSoftLight();
        }

        private static void EnsureSoftLight()
        {
            GameObject lightObject = GameObject.Find("Gradient Soft Shadow Light");
            if (lightObject == null) lightObject = new GameObject("Gradient Soft Shadow Light");
            Light light = lightObject.GetComponent<Light>();
            if (light == null) light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.94f, 0.86f);
            light.intensity = 0.65f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.35f;
            lightObject.transform.rotation = Quaternion.Euler(38f, -32f, 0f);
        }

        private static void EnsureCamera()
        {
            if (Camera.main != null) return;
            var cameraObject = new GameObject("Gradient Demo Camera");
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.025f, 0.035f, 0.055f);
            cameraObject.AddComponent<AudioListener>();
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 3.5f, -12f), Quaternion.Euler(12f, 0f, 0f));
        }

    }
}
