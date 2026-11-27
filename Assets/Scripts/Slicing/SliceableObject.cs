using System.Collections.Generic;
using UnityEngine;

namespace SliceDemo
{
    /// <summary>
    /// Marks a 3D object as sliceable. Automatically bakes normalized original
    /// local positions into UV2 on Awake so any custom 3D model works with the
    /// procedural cross-section shader across multiple cuts.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SliceableObject : MonoBehaviour
    {
        [Header("Cross-Section Settings")]
        [Tooltip("Material applied to newly generated inner cut faces.")]
        public Material innerMaterial;

        [Tooltip("Maximum number of times a piece can be sliced recursively.")]
        public int maxSliceGeneration = 6;

        [Tooltip("Minimum bounding box volume required to allow further slicing.")]
        public float minSliceVolume = 0.002f;

        [Header("Physics Impulse")]
        [Tooltip("Separation velocity applied perpendicular to the cut plane.")]
        public float separationImpulse = 0.35f;

        [Tooltip("Gentle spin torque applied to newly sliced halves.")]
        public float separationTorque = 0.15f;

        [HideInInspector]
        public int sliceGeneration = 0;

        [HideInInspector]
        public bool uv2Baked = false;

        public static readonly List<SliceableObject> ActiveObjects = new List<SliceableObject>();

        private void OnEnable()
        {
            if (!ActiveObjects.Contains(this))
                ActiveObjects.Add(this);
        }

        private void OnDisable()
        {
            ActiveObjects.Remove(this);
        }

        private void Start()
        {
            BakeOriginalLocalPositionToUv2();
        }

        /// <summary>
        /// Stores normalized [-1, 1] vertex coordinates relative to the original
        /// mesh bounds into UV2 (channel 1) so the cross-section shader knows
        /// exact rind/pith/flesh depth even after many cuts and physics tumbling.
        /// </summary>
        public void BakeOriginalLocalPositionToUv2()
        {
            if (uv2Baked) return;

            MeshFilter mf = GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;

            Mesh src = mf.sharedMesh;
            List<Vector3> existing = new List<Vector3>();
            src.GetUVs(1, existing);

            if (existing.Count == src.vertexCount)
            {
                uv2Baked = true;
                return;
            }

            // Clone mesh so we don't mutate shared asset in Project folder
            Mesh instanceMesh = Instantiate(src);
            instanceMesh.name = src.name + "_Instance";
            Vector3[] verts = instanceMesh.vertices;
            Bounds b = instanceMesh.bounds;

            float rx = Mathf.Max(b.extents.x, 0.001f);
            float ry = Mathf.Max(b.extents.y, 0.001f);
            float rz = Mathf.Max(b.extents.z, 0.001f);

            List<Vector3> uv2 = new List<Vector3>(verts.Length);
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 p = verts[i] - b.center;
                uv2.Add(new Vector3(p.x / rx, p.y / ry, p.z / rz));
            }

            instanceMesh.SetUVs(1, uv2);
            mf.sharedMesh = instanceMesh;

            MeshCollider col = GetComponent<MeshCollider>();
            if (col != null)
            {
                col.convex = true;
                col.sharedMesh = instanceMesh;
            }

            uv2Baked = true;
        }

        public bool CanSlice()
        {
            if (sliceGeneration >= maxSliceGeneration) return false;

            MeshFilter mf = GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return false;

            Vector3 size = Vector3.Scale(mf.sharedMesh.bounds.size, transform.lossyScale);
            float vol = size.x * size.y * size.z;
            return vol >= minSliceVolume;
        }

        public void CopySettingsFrom(SliceableObject other)
        {
            innerMaterial = other.innerMaterial;
            maxSliceGeneration = other.maxSliceGeneration;
            minSliceVolume = other.minSliceVolume;
            separationImpulse = other.separationImpulse;
            separationTorque = other.separationTorque;
            sliceGeneration = other.sliceGeneration + 1;
            uv2Baked = true;
        }
    }
}
