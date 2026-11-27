using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SliceDemo
{
    /// <summary>
    /// Handles mouse/touch swipe input, renders a glowing blade trail,
    /// and slices any SliceableObject intersected by the swipe plane.
    /// </summary>
    public class SliceController : MonoBehaviour
    {
        [Header("Slicing")]
        public Camera mainCamera;
        public Material defaultInnerMaterial;
        public float minSwipePixels = 20f;
        public float trailDepthFromCamera = 3.5f;

        [Header("Respawn")]
        public GameObject watermelonPrefab;
        public Vector3 spawnPosition = new Vector3(-0.75f, 0.75f, 0f);
        public GameObject orangePrefab;
        public Vector3 orangeSpawnPosition = new Vector3(0.75f, 0.75f, 0f);

        private bool isSwiping;
        private Vector2 swipeStartScreen;
        private Vector2 swipeEndScreen;
        private LineRenderer bladeTrail;
        private readonly List<Vector3> trailPoints = new List<Vector3>();

        private void Awake()
        {
            if (mainCamera == null)
                mainCamera = Camera.main;

            CreateBladeTrail();
        }

        private void CreateBladeTrail()
        {
            GameObject trailGo = new GameObject("BladeTrail");
            trailGo.transform.SetParent(transform);
            bladeTrail = trailGo.AddComponent<LineRenderer>();
            bladeTrail.positionCount = 0;
            bladeTrail.startWidth = 0.06f;
            bladeTrail.endWidth = 0.01f;
            bladeTrail.numCapVertices = 4;
            bladeTrail.useWorldSpace = true;

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Unlit/Color");
            Material trailMat = new Material(unlit);
            trailMat.color = new Color(0.95f, 0.98f, 1f, 1f);
            bladeTrail.sharedMaterial = trailMat;
            bladeTrail.startColor = Color.white;
            bladeTrail.endColor = new Color(0.3f, 0.85f, 1f, 0.2f);
        }

        private void Update()
        {
            HandleInput();

            if (WasResetPressed())
            {
                RespawnWatermelon();
            }
        }

        private void HandleInput()
        {
            GetPointerState(out bool pressedThisFrame, out bool isHeld, out bool releasedThisFrame, out Vector2 screenPos);

            if (pressedThisFrame)
            {
                isSwiping = true;
                swipeStartScreen = screenPos;
                swipeEndScreen = screenPos;
                trailPoints.Clear();
                AddTrailPoint(screenPos);
            }
            else if (isHeld && isSwiping)
            {
                swipeEndScreen = screenPos;
                if (trailPoints.Count == 0 || Vector3.Distance(trailPoints[trailPoints.Count - 1], ScreenToTrailWorld(screenPos)) > 0.05f)
                {
                    AddTrailPoint(screenPos);
                }
            }
            else if (releasedThisFrame && isSwiping)
            {
                isSwiping = false;
                swipeEndScreen = screenPos;
                PerformSlice(swipeStartScreen, swipeEndScreen);
                trailPoints.Clear();
                bladeTrail.positionCount = 0;
            }
        }

        private void AddTrailPoint(Vector2 screenPos)
        {
            Vector3 world = ScreenToTrailWorld(screenPos);
            trailPoints.Add(world);
            if (trailPoints.Count > 20)
                trailPoints.RemoveAt(0);

            bladeTrail.positionCount = trailPoints.Count;
            bladeTrail.SetPositions(trailPoints.ToArray());
        }

        private Vector3 ScreenToTrailWorld(Vector2 screenPos)
        {
            return mainCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, trailDepthFromCamera));
        }

        private void PerformSlice(Vector2 startScreen, Vector2 endScreen)
        {
            if (Vector2.Distance(startScreen, endScreen) < minSwipePixels)
                return;

            Ray rayA = mainCamera.ScreenPointToRay(startScreen);
            Ray rayB = mainCamera.ScreenPointToRay(endScreen);

            Vector3 camPos = mainCamera.transform.position;
            Vector3 dirA = rayA.direction.normalized;
            Vector3 dirB = rayB.direction.normalized;

            Vector3 planeNormal = Vector3.Cross(dirA, dirB).normalized;
            if (planeNormal.sqrMagnitude < 0.001f)
                return;

            Plane cutPlane = new Plane(planeNormal, camPos);

            // Snapshot active sliceables so newly spawned pieces aren't sliced in the same frame
            List<SliceableObject> candidates = new List<SliceableObject>(SliceableObject.ActiveObjects);

            foreach (SliceableObject obj in candidates)
            {
                if (obj == null || !obj.CanSlice()) continue;

                // Quick screen-space intersection check against object's bounding box
                if (!DoesSwipeCrossBounds(obj, startScreen, endScreen))
                    continue;

                Material mat = obj.innerMaterial != null ? obj.innerMaterial : defaultInnerMaterial;
                if (MeshSlicer.Slice(obj.gameObject, cutPlane, mat, out GameObject posGo, out GameObject negGo))
                {
                    ApplySeparationPhysics(posGo, negGo, planeNormal, obj.separationImpulse, obj.separationTorque);
                    Destroy(obj.gameObject);
                }
            }
        }

        private bool DoesSwipeCrossBounds(SliceableObject obj, Vector2 startScreen, Vector2 endScreen)
        {
            MeshRenderer mr = obj.GetComponent<MeshRenderer>();
            if (mr == null) return false;

            Bounds b = mr.bounds;
            Vector3 centerScreen3 = mainCamera.WorldToScreenPoint(b.center);
            if (centerScreen3.z < 0f) return false;

            // Project 8 bounds corners to screen space to form a 2D AABB
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);

            Vector3 c = b.center;
            Vector3 e = b.extents;
            for (int x = -1; x <= 1; x += 2)
            {
                for (int y = -1; y <= 1; y += 2)
                {
                    for (int z = -1; z <= 1; z += 2)
                    {
                        Vector3 sp = mainCamera.WorldToScreenPoint(c + new Vector3(e.x * x, e.y * y, e.z * z));
                        if (sp.x < min.x) min.x = sp.x;
                        if (sp.y < min.y) min.y = sp.y;
                        if (sp.x > max.x) max.x = sp.x;
                        if (sp.y > max.y) max.y = sp.y;
                    }
                }
            }

            return LineIntersectsRect(startScreen, endScreen, min, max);
        }

        private static bool LineIntersectsRect(Vector2 p1, Vector2 p2, Vector2 min, Vector2 max)
        {
            // Liang-Barsky line clipping
            float t0 = 0f, t1 = 1f;
            Vector2 d = p2 - p1;

            if (!Clip(-d.x, p1.x - min.x, ref t0, ref t1)) return false;
            if (!Clip(d.x, max.x - p1.x, ref t0, ref t1)) return false;
            if (!Clip(-d.y, p1.y - min.y, ref t0, ref t1)) return false;
            if (!Clip(d.y, max.y - p1.y, ref t0, ref t1)) return false;

            return t0 <= t1;
        }

        private static bool Clip(float p, float q, ref float t0, ref float t1)
        {
            if (Mathf.Abs(p) < 1e-6f)
                return q >= 0f;

            float r = q / p;
            if (p < 0f)
            {
                if (r > t1) return false;
                if (r > t0) t0 = r;
            }
            else
            {
                if (r < t0) return false;
                if (r < t1) t1 = r;
            }
            return true;
        }

        private static void ApplySeparationPhysics(GameObject posGo, GameObject negGo, Vector3 normal, float impulse, float torque)
        {
            Rigidbody posRb = posGo.GetComponent<Rigidbody>();
            Rigidbody negRb = negGo.GetComponent<Rigidbody>();

            if (posRb != null)
            {
                posRb.AddForce((normal * impulse) + Vector3.up * (impulse * 0.1f), ForceMode.VelocityChange);
                posRb.AddTorque(Random.insideUnitSphere * torque, ForceMode.VelocityChange);
            }

            if (negRb != null)
            {
                negRb.AddForce((-normal * impulse) + Vector3.up * (impulse * 0.1f), ForceMode.VelocityChange);
                negRb.AddTorque(Random.insideUnitSphere * torque, ForceMode.VelocityChange);
            }
        }

        public void RespawnWatermelon()
        {
            List<SliceableObject> existing = new List<SliceableObject>(SliceableObject.ActiveObjects);
            foreach (var obj in existing)
            {
                if (obj != null) Destroy(obj.gameObject);
            }

            if (watermelonPrefab != null)
            {
                Instantiate(watermelonPrefab, spawnPosition, Quaternion.Euler(0f, 20f, 0f));
            }
            if (orangePrefab != null)
            {
                Instantiate(orangePrefab, orangeSpawnPosition, Quaternion.Euler(0f, -15f, 0f));
            }
        }

        private static void GetPointerState(out bool down, out bool held, out bool up, out Vector2 pos)
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                down = Mouse.current.leftButton.wasPressedThisFrame;
                held = Mouse.current.leftButton.isPressed;
                up = Mouse.current.leftButton.wasReleasedThisFrame;
                pos = Mouse.current.position.ReadValue();
                return;
            }
            if (Touchscreen.current != null)
            {
                var touch = Touchscreen.current.primaryTouch;
                down = touch.press.wasPressedThisFrame;
                held = touch.press.isPressed;
                up = touch.press.wasReleasedThisFrame;
                pos = touch.position.ReadValue();
                return;
            }
            down = held = up = false;
            pos = Vector2.zero;
#else
            down = Input.GetMouseButtonDown(0);
            held = Input.GetMouseButton(0);
            up = Input.GetMouseButtonUp(0);
            pos = Input.mousePosition;
#endif
        }

        private static bool WasResetPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.R);
#endif
        }
    }
}
