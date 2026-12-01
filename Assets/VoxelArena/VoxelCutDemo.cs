using UnityEngine;
using UnityEngine.InputSystem;

namespace VoxelArena
{
    public sealed class VoxelCutDemo : MonoBehaviour
    {
        private Camera view;
        private VoxelRobot robot;
        private VoxelRobot.Model model;
        private Material stageMaterial;
        private Vector2 swipeStart;
        private bool held;
        private Rect nextModelButton;

        private void Start()
        {
            view = Camera.main;
            view.orthographic = true;
            view.transform.position = new Vector3(3.1f, 4.2f, -7f);
            view.transform.LookAt(new Vector3(0f, 0.9f, 0f));
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color32(38, 63, 105, 255);

            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "Workshop floor";
            stage.transform.SetParent(transform);
            stage.transform.position = new Vector3(0f, -0.16f, 0f);
            stage.transform.localScale = new Vector3(8f, 0.2f, 8f);
            stageMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color32(85, 110, 150, 255) };
            stage.GetComponent<Renderer>().sharedMaterial = stageMaterial;
            ShowModel();
        }

        private void Update()
        {
            view.orthographicSize = Mathf.Max(1.7f, 0.95f / view.aspect);
            var touch = Touchscreen.current?.primaryTouch;
            var mouse = Mouse.current;
            bool touchActive = touch != null && (touch.press.isPressed || touch.press.wasReleasedThisFrame);
            bool pressed = touchActive ? touch.press.wasPressedThisFrame : mouse?.leftButton.wasPressedThisFrame == true;
            bool released = touchActive ? touch.press.wasReleasedThisFrame : mouse?.leftButton.wasReleasedThisFrame == true;
            Vector2 point = touchActive ? touch.position.ReadValue() : mouse?.position.ReadValue() ?? Vector2.zero;
            if (pressed)
            {
                swipeStart = point;
                held = true;
            }

            if (released && held)
            {
                held = false;
                Vector2 drag = point - swipeStart;
                if (drag.magnitude >= Screen.height * 0.035f)
                    SwipeCut(point, drag);
                else if (nextModelButton.Contains(new Vector2(point.x, Screen.height - point.y)))
                {
                    model = (VoxelRobot.Model)(((int)model + 1) % 3);
                    ShowModel();
                }
            }

            if (Keyboard.current?.rKey.wasPressedThisFrame == true)
                ShowModel();
        }

        private void SwipeCut(Vector2 end, Vector2 drag)
        {
            Vector3 swipe = view.transform.right * drag.x + view.transform.up * drag.y;
            Vector3 normal = Vector3.Cross(view.transform.forward, swipe).normalized;
            for (int i = 0; i <= 12; i++)
            {
                Vector2 point = Vector2.Lerp(swipeStart, end, i / 12f);
                if (Physics.Raycast(view.ScreenPointToRay(point), out var hit)
                    && hit.collider.gameObject == robot.gameObject)
                {
                    robot.Cut(new Plane(normal, hit.point));
                    return;
                }
            }
        }

        private void ShowModel()
        {
            if (robot != null)
            {
                robot.gameObject.SetActive(false);
                Destroy(robot.gameObject);
            }
            var actor = new GameObject(model.ToString());
            actor.transform.SetParent(transform, false);
            robot = actor.AddComponent<VoxelRobot>();
            robot.Build(model);
        }

        private void OnGUI()
        {
            float unit = Mathf.Min(Screen.width / 400f, Screen.height / 700f);
            Rect safe = Screen.safeArea;
            float top = Screen.height - safe.yMax;
            var label = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.RoundToInt(22f * unit)
            };
            label.normal.textColor = Color.white;
            label.hover.textColor = Color.white;
            label.active.textColor = Color.white;
            label.focused.textColor = Color.white;
            GUI.Label(new Rect(safe.x, top + 20f * unit, safe.width, 40f * unit), "Swipe across the robot", label);

            nextModelButton = new Rect(safe.center.x - 100f * unit, Screen.height - safe.yMin - 65f * unit, 200f * unit, 44f * unit);
            GUI.Box(nextModelButton, GUIContent.none);
            GUI.Label(nextModelButton, $"{model}  /  Next", label);
        }

        private void OnDestroy()
        {
            if (stageMaterial != null)
                Destroy(stageMaterial);
        }
    }
}
