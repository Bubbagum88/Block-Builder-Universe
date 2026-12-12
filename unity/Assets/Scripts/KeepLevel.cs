using UnityEngine;

namespace BlockBuilder
{
    /// <summary>
    /// Keeps a grabbed object level (it may only turn around the vertical axis)
    /// and its size within limits, after the grab has moved it each frame.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class KeepLevel : MonoBehaviour
    {
        [Tooltip("Smallest size, in metres per block.")]
        public float minScale = 0.004f;
        [Tooltip("Largest size, in metres per block (life size).")]
        public float maxScale = 1f;

        void LateUpdate()
        {
            var t = transform;
            var fwd = Vector3.ProjectOnPlane(t.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.ProjectOnPlane(t.up, Vector3.up);
            if (fwd.sqrMagnitude > 1e-6f) t.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            float s = Mathf.Clamp(t.localScale.x, minScale, maxScale);
            t.localScale = new Vector3(s, s, s);
        }
    }
}
