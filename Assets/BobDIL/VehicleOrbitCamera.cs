using UnityEngine;

namespace BobDIL
{
    [DisallowMultipleComponent]
    public sealed class VehicleOrbitCamera : MonoBehaviour
    {
        public Transform target;
        public float distance = 4;
        public float yaw = -140;
        public float pitch = 23;
        public Vector3 focusOffset = new Vector3(0, 0.12f, 0);

        public void SetView(int preset)
        {
            if (preset == 0) { yaw = -140; pitch = 23; }
            else if (preset == 1) { yaw = -90; pitch = 8; }
            else { yaw = 180; pitch = 85; }
            Apply();
        }

        void LateUpdate()
        {
            if (target == null) return;
            if (Input.GetMouseButton(1))
            {
                yaw += Input.GetAxisRaw("Mouse X") * 3;
                pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 3, 3, 85);
            }
            // Leave scrolling over the control panel to the UI.
            if (Input.mousePosition.x > 320 * Mathf.Max(1, Screen.height / 850f))
                distance = Mathf.Clamp(distance * Mathf.Exp(-Input.mouseScrollDelta.y * 0.12f), 1.4f, 12);
            Apply();
        }

        public void Apply()
        {
            if (target == null) return;
            var focus = target.position + target.rotation * focusOffset;
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            transform.SetPositionAndRotation(focus + rotation * Vector3.back * distance, rotation);
        }
    }
}
