using System.Collections.Generic;
using UnityEngine;

namespace SliceDemo
{
    /// <summary>
    /// Generates a smooth ellipsoid watermelon mesh at runtime if no custom mesh
    /// is assigned to the MeshFilter. If you assign your own custom .fbx/.obj
    /// watermelon model to the MeshFilter, this component leaves it untouched.
    /// </summary>
    [RequireComponent(typeof(MeshFilter))]
    public class ProceduralWatermelon : MonoBehaviour
    {
        public Vector3 radii = new Vector3(0.62f, 0.45f, 0.45f);
        public int longitudeSegments = 32;
        public int latitudeSegments = 20;

        private void Awake()
        {
            MeshFilter mf = GetComponent<MeshFilter>();
            if (mf.sharedMesh == null)
            {
                Mesh mesh = BuildEllipsoid(radii, longitudeSegments, latitudeSegments);
                mf.sharedMesh = mesh;

                MeshCollider col = GetComponent<MeshCollider>();
                if (col != null)
                {
                    col.sharedMesh = mesh;
                    col.convex = true;
                }
            }
        }

        public static Mesh BuildEllipsoid(Vector3 radii, int lonSeg, int latSeg)
        {
            Mesh mesh = new Mesh();
            mesh.name = "ProceduralWatermelon";

            int vertCount = (lonSeg + 1) * (latSeg + 1);
            List<Vector3> verts = new List<Vector3>(vertCount);
            List<Vector3> normals = new List<Vector3>(vertCount);
            List<Vector2> uv0 = new List<Vector2>(vertCount);
            List<Vector3> uv2 = new List<Vector3>(vertCount);

            for (int lat = 0; lat <= latSeg; lat++)
            {
                float v = (float)lat / latSeg;
                float phi = v * Mathf.PI;
                float sinPhi = Mathf.Sin(phi);
                float cosPhi = Mathf.Cos(phi);

                for (int lon = 0; lon <= lonSeg; lon++)
                {
                    float u = (float)lon / lonSeg;
                    float theta = u * Mathf.PI * 2f;
                    float sinTheta = Mathf.Sin(theta);
                    float cosTheta = Mathf.Cos(theta);

                    Vector3 unitPos = new Vector3(
                        cosPhi,
                        sinPhi * sinTheta,
                        sinPhi * cosTheta
                    );

                    Vector3 pos = Vector3.Scale(unitPos, radii);
                    Vector3 normal = new Vector3(
                        unitPos.x / radii.x,
                        unitPos.y / radii.y,
                        unitPos.z / radii.z
                    ).normalized;

                    verts.Add(pos);
                    normals.Add(normal);
                    uv0.Add(new Vector2(u, v));
                    uv2.Add(unitPos); // Already normalized [-1, 1] relative to original ellipsoid
                }
            }

            List<int> tris = new List<int>(lonSeg * latSeg * 6);
            for (int lat = 0; lat < latSeg; lat++)
            {
                for (int lon = 0; lon < lonSeg; lon++)
                {
                    int current = lat * (lonSeg + 1) + lon;
                    int next = current + lonSeg + 1;

                    tris.Add(current);
                    tris.Add(next);
                    tris.Add(current + 1);

                    tris.Add(current + 1);
                    tris.Add(next);
                    tris.Add(next + 1);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv2);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
