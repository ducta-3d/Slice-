using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SliceDemo
{
    /// <summary>
    /// Orbit camera around the table target with Right Mouse Drag,
    /// and zoom in/out with Mouse Scroll Wheel.
    /// </summary>
    public class CameraOrbitZoom : MonoBehaviour
    {
        public Vector3 targetOffset = new Vector3(0f, 0.35f, 0f);
        public float rotateSpeed = 0.25f;
        public float zoomSpeed = 0.65f;
        public float minDistance = 1.2f;
        public float maxDistance = 8.0f;
        public float minPitch = 10f;
        public float maxPitch = 80f;

        private float yaw;
        private float pitch;
        private float distance;

        private void Start()
        {
            Vector3 toCam = transform.position - targetOffset;
            distance = Mathf.Clamp(toCam.magnitude, minDistance, maxDistance);
            Vector3 angles = transform.eulerAngles;
            yaw = angles.y;
            pitch = angles.x;
            if (pitch > 180f) pitch -= 360f;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        private void LateUpdate()
        {
            GetOrbitZoomInput(out bool rightHeld, out Vector2 delta, out float scroll);

            if (rightHeld)
            {
                yaw += delta.x * rotateSpeed;
                pitch -= delta.y * rotateSpeed;
                pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            }

            if (Mathf.Abs(scroll) > 0.001f)
            {
                distance = Mathf.Clamp(distance - scroll * zoomSpeed, minDistance, maxDistance);
            }

            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            transform.position = targetOffset - (rot * Vector3.forward * distance);
            transform.rotation = rot;
        }

        private static void GetOrbitZoomInput(out bool rightHeld, out Vector2 delta, out float scroll)
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                rightHeld = Mouse.current.rightButton.isPressed;
                delta = Mouse.current.delta.ReadValue();
                float rawScroll = Mouse.current.scroll.ReadValue().y;
                // Handle both normalized (+/-1..3) and raw Win32 (+/-120) scroll values
                scroll = Mathf.Abs(rawScroll) > 10f ? rawScroll / 120f : rawScroll;
                return;
            }
            rightHeld = false;
            delta = Vector2.zero;
            scroll = 0f;
#else
            rightHeld = Input.GetMouseButton(1);
            delta = new Vector2(Input.GetAxis("Mouse X") * 15f, Input.GetAxis("Mouse Y") * 15f);
            scroll = Input.mouseScrollDelta.y;
#endif
        }
    }
}
