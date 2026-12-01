using System.Collections;
using UnityEngine;

namespace VoxelArena
{
    public sealed class VoxelKnifeLoop : MonoBehaviour
    {
        private Material steel;
        private Material edgeMaterial;
        private Material grip;
        private Material floorMaterial;
        private Sprite bladeHalo;
        private Texture2D bladeHaloTexture;

        private IEnumerator Start()
        {
            var camera = Camera.main;
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(1.95f, 1.1f / camera.aspect);
            camera.transform.position = new Vector3(3.1f, 2.5f, -7f);
            camera.transform.LookAt(new Vector3(0f, 1.15f, 0f));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(42, 69, 108, 255);

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            steel = new Material(shader) { color = new Color32(197, 230, 250, 255) };
            edgeMaterial = new Material(shader) { color = new Color32(210, 253, 255, 255) };
            edgeMaterial.EnableKeyword("_EMISSION");
            edgeMaterial.SetColor("_EmissionColor", new Color(0.65f, 0.96f, 1f) * 2.2f);
            grip = new Material(shader) { color = new Color32(53, 63, 107, 255) };
            floorMaterial = new Material(shader) { color = new Color32(94, 125, 165, 255) };
            MakeBox("Floor", transform, new Vector3(0f, -0.15f, 0f), new Vector3(8f, 0.19f, 8f), floorMaterial, true);

            var knife = new GameObject("Knife").transform;
            knife.SetParent(transform, false);
            knife.localRotation = Quaternion.Euler(90f, 0f, 0f);
            MakeBox("Blade", knife, new Vector3(0f, 0.45f, 0f), new Vector3(0.055f, 0.94f, 0.39f), steel);
            MakeBox("Cutting edge", knife, new Vector3(0f, 0.42f, 0.19f), new Vector3(0.066f, 0.86f, 0.036f), edgeMaterial);
            MakeBox("Guard", knife, new Vector3(0f, 0.94f, 0f), new Vector3(0.11f, 0.08f, 0.48f), grip);
            MakeBox("Handle", knife, new Vector3(0f, 1.10f, 0f), new Vector3(0.10f, 0.26f, 0.22f), grip);
            CreateBladeHalo(knife, camera);

            while (true)
            {
                var actor = new GameObject("Slicing target");
                actor.transform.SetParent(transform, false);
                var robot = actor.AddComponent<VoxelRobot>();
                robot.Build(VoxelRobot.Model.Ranged);

                knife.gameObject.SetActive(true);
                var startPosition = new Vector3(0f, 2.66f, -0.46f);
                var endPosition = new Vector3(0f, -0.025f, -0.46f);
                var cut = new Plane(actor.transform.right, actor.transform.position);
                knife.localPosition = startPosition;
                yield return new WaitForSeconds(0.60f);

                float start = Time.time;
                const float duration = 10f;
                const float cuttingEdgeOffset = 0.195f;
                float previousEdge = startPosition.y - cuttingEdgeOffset;
                while (Time.time - start < duration)
                {
                    float progress = Mathf.Clamp01((Time.time - start) / duration);
                    knife.localPosition = Vector3.Lerp(startPosition, endPosition, progress);
                    float edge = knife.localPosition.y - cuttingEdgeOffset;
                    robot.SweepBlade(previousEdge, edge, 0.0275f, -0.48f, 0.46f);
                    previousEdge = edge;
                    yield return null;
                }
                knife.localPosition = endPosition;
                float finalEdge = endPosition.y - cuttingEdgeOffset;
                robot.SweepBlade(previousEdge, finalEdge, 0.0275f, -0.48f, 0.46f);
                while (robot.BladeVoxelsAreMelting)
                {
                    robot.SweepBlade(finalEdge, finalEdge, 0.0275f, -0.48f, 0.46f);
                    yield return null;
                }
                robot.Cut(cut);
                yield return null;

                knife.gameObject.SetActive(false);
                yield return new WaitForSeconds(8.8f);
                Destroy(actor);
                yield return null;
            }
        }

        private void CreateBladeHalo(Transform knife, Camera camera)
        {
            const int size = 64;
            bladeHaloTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size) * 2f - Vector2.one;
                float fade = Mathf.Clamp01(1f - p.magnitude);
                pixels[y * size + x] = new Color(1f, 1f, 1f, fade * fade);
            }
            bladeHaloTexture.SetPixels(pixels);
            bladeHaloTexture.Apply(false, true);
            bladeHalo = Sprite.Create(bladeHaloTexture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            for (int index = 0; index < 6; index++)
            {
                var glow = new GameObject("Blade glow").AddComponent<SpriteRenderer>();
                glow.transform.SetParent(knife, false);
                glow.transform.localPosition = new Vector3(0f, 0.03f + index * 0.148f, 0.194f);
                glow.transform.rotation = camera.transform.rotation;
                glow.transform.localScale = Vector3.one * 0.32f;
                glow.sprite = bladeHalo;
                glow.color = new Color(0.26f, 0.95f, 1f, 0.78f);
            }
        }

        private static void MakeBox(string objectName, Transform parent, Vector3 position, Vector3 size,
            Material material, bool solid = false)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = objectName;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
            if (!solid)
                box.GetComponent<Collider>().enabled = false;
        }

        private void OnDestroy()
        {
            Destroy(steel);
            Destroy(edgeMaterial);
            Destroy(grip);
            Destroy(floorMaterial);
            Destroy(bladeHalo);
            Destroy(bladeHaloTexture);
        }
    }
}
