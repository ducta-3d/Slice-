using System.Collections.Generic;
using UnityEngine;

namespace SliceDemo
{
    /// <summary>
    /// Dynamic 3D mesh slicer that splits meshes along a world-space plane,
    /// preserves interpolated UV2 (normalized original local position) for procedural
    /// cross-section shaders, and caps the cut faces with proper triangulation.
    /// </summary>
    public static class MeshSlicer
    {
        private struct CutVertex
        {
            public Vector3 pos;
            public Vector3 normal;
            public Vector2 uv0;
            public Vector3 uv2;
        }

        private struct CutEdge
        {
            public CutVertex a;
            public CutVertex b;
        }

        private class MeshBuilder
        {
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly List<Vector3> normals = new List<Vector3>();
            public readonly List<Vector2> uv0s = new List<Vector2>();
            public readonly List<Vector3> uv2s = new List<Vector3>();
            public readonly List<List<int>> submeshes = new List<List<int>>();

            public void EnsureSubmeshCount(int count)
            {
                while (submeshes.Count < count)
                {
                    submeshes.Add(new List<int>());
                }
            }

            public int AddVertex(Vector3 pos, Vector3 normal, Vector2 uv0, Vector3 uv2)
            {
                int idx = vertices.Count;
                vertices.Add(pos);
                normals.Add(normal);
                uv0s.Add(uv0);
                uv2s.Add(uv2);
                return idx;
            }

            public void AddTriangle(int submesh, CutVertex a, CutVertex b, CutVertex c)
            {
                int ia = AddVertex(a.pos, a.normal, a.uv0, a.uv2);
                int ib = AddVertex(b.pos, b.normal, b.uv0, b.uv2);
                int ic = AddVertex(c.pos, c.normal, c.uv0, c.uv2);
                submeshes[submesh].Add(ia);
                submeshes[submesh].Add(ib);
                submeshes[submesh].Add(ic);
            }

            public Mesh ToMesh(string name)
            {
                Mesh mesh = new Mesh();
                mesh.name = name;
                if (vertices.Count > 65535)
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv0s);
                mesh.SetUVs(1, uv2s);

                int nonEmptySubmeshes = 0;
                for (int i = 0; i < submeshes.Count; i++)
                {
                    if (submeshes[i].Count > 0) nonEmptySubmeshes++;
                }

                mesh.subMeshCount = submeshes.Count;
                for (int i = 0; i < submeshes.Count; i++)
                {
                    mesh.SetTriangles(submeshes[i], i, true);
                }

                mesh.RecalculateBounds();
                return mesh;
            }
        }

        public static bool Slice(
            GameObject target,
            Plane worldPlane,
            Material innerMaterial,
            out GameObject positiveGo,
            out GameObject negativeGo)
        {
            positiveGo = null;
            negativeGo = null;

            MeshFilter mf = target.GetComponent<MeshFilter>();
            MeshRenderer mr = target.GetComponent<MeshRenderer>();
            if (mf == null || mf.sharedMesh == null || mr == null)
                return false;

            Mesh sourceMesh = mf.sharedMesh;
            Transform tr = target.transform;

            // Convert world plane to local space (correctly handling non-uniform scale)
            Vector3 localPoint = tr.InverseTransformPoint(worldPlane.normal * -worldPlane.distance);
            Vector3 localNormal = tr.localToWorldMatrix.transpose.MultiplyVector(worldPlane.normal).normalized;
            Plane localPlane = new Plane(localNormal, localPoint);

            Vector3[] srcVerts = sourceMesh.vertices;
            Vector3[] srcNormals = sourceMesh.normals;
            Vector2[] srcUv0 = sourceMesh.uv;

            List<Vector3> srcUv2 = new List<Vector3>();
            sourceMesh.GetUVs(1, srcUv2);
            bool hasUv2 = srcUv2.Count == srcVerts.Length;
            if (!hasUv2)
            {
                srcUv2 = ComputeFallbackUv2(srcVerts, sourceMesh.bounds);
            }

            bool hasNormals = srcNormals != null && srcNormals.Length == srcVerts.Length;
            bool hasUv0 = srcUv0 != null && srcUv0.Length == srcVerts.Length;

            int subMeshCount = sourceMesh.subMeshCount;
            Material[] srcMaterials = mr.sharedMaterials;

            // Find if innerMaterial already exists in materials list
            int innerSubmeshIndex = -1;
            for (int i = 0; i < srcMaterials.Length; i++)
            {
                if (srcMaterials[i] == innerMaterial)
                {
                    innerSubmeshIndex = i;
                    break;
                }
            }

            int totalSubmeshes = innerSubmeshIndex >= 0 ? subMeshCount : subMeshCount + 1;
            if (innerSubmeshIndex < 0)
            {
                innerSubmeshIndex = subMeshCount;
            }

            MeshBuilder posBuilder = new MeshBuilder();
            MeshBuilder negBuilder = new MeshBuilder();
            posBuilder.EnsureSubmeshCount(totalSubmeshes);
            negBuilder.EnsureSubmeshCount(totalSubmeshes);

            List<CutEdge> cutEdges = new List<CutEdge>();

            for (int s = 0; s < subMeshCount; s++)
            {
                int[] tris = sourceMesh.GetTriangles(s);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int i0 = tris[i];
                    int i1 = tris[i + 1];
                    int i2 = tris[i + 2];

                    CutVertex v0 = MakeCutVertex(i0, srcVerts, srcNormals, srcUv0, srcUv2, hasNormals, hasUv0);
                    CutVertex v1 = MakeCutVertex(i1, srcVerts, srcNormals, srcUv0, srcUv2, hasNormals, hasUv0);
                    CutVertex v2 = MakeCutVertex(i2, srcVerts, srcNormals, srcUv0, srcUv2, hasNormals, hasUv0);

                    float d0 = localPlane.GetDistanceToPoint(v0.pos);
                    float d1 = localPlane.GetDistanceToPoint(v1.pos);
                    float d2 = localPlane.GetDistanceToPoint(v2.pos);

                    bool p0 = d0 >= 0f;
                    bool p1 = d1 >= 0f;
                    bool p2 = d2 >= 0f;

                    if (p0 && p1 && p2)
                    {
                        posBuilder.AddTriangle(s, v0, v1, v2);
                    }
                    else if (!p0 && !p1 && !p2)
                    {
                        negBuilder.AddTriangle(s, v0, v1, v2);
                    }
                    else
                    {
                        SplitTriangle(
                            s,
                            v0, v1, v2,
                            d0, d1, d2,
                            p0, p1, p2,
                            posBuilder, negBuilder, cutEdges);
                    }
                }
            }

            if (cutEdges.Count < 3 || posBuilder.vertices.Count < 4 || negBuilder.vertices.Count < 4)
            {
                return false;
            }

            // Cap the cut cross-section on both pieces
            CapCutEdges(cutEdges, localNormal, innerSubmeshIndex, posBuilder, negBuilder);

            Mesh posMesh = posBuilder.ToMesh(sourceMesh.name + "_Pos");
            Mesh negMesh = negBuilder.ToMesh(sourceMesh.name + "_Neg");

            if (!IsValidVolume(posMesh, tr.lossyScale) || !IsValidVolume(negMesh, tr.lossyScale))
            {
                Object.Destroy(posMesh);
                Object.Destroy(negMesh);
                return false;
            }

            Material[] finalMaterials;
            if (innerSubmeshIndex < srcMaterials.Length)
            {
                finalMaterials = srcMaterials;
            }
            else
            {
                finalMaterials = new Material[srcMaterials.Length + 1];
                for (int i = 0; i < srcMaterials.Length; i++) finalMaterials[i] = srcMaterials[i];
                finalMaterials[srcMaterials.Length] = innerMaterial;
            }

            positiveGo = CreatePieceObject(target, posMesh, finalMaterials, "_Pos");
            negativeGo = CreatePieceObject(target, negMesh, finalMaterials, "_Neg");

            return true;
        }

        private static CutVertex MakeCutVertex(
            int index,
            Vector3[] verts,
            Vector3[] normals,
            Vector2[] uv0,
            List<Vector3> uv2,
            bool hasNormals,
            bool hasUv0)
        {
            return new CutVertex
            {
                pos = verts[index],
                normal = hasNormals ? normals[index] : Vector3.up,
                uv0 = hasUv0 ? uv0[index] : Vector2.zero,
                uv2 = uv2[index]
            };
        }

        private static CutVertex LerpVertex(CutVertex a, CutVertex b, float t)
        {
            return new CutVertex
            {
                pos = Vector3.Lerp(a.pos, b.pos, t),
                normal = Vector3.Slerp(a.normal, b.normal, t).normalized,
                uv0 = Vector2.Lerp(a.uv0, b.uv0, t),
                uv2 = Vector3.Lerp(a.uv2, b.uv2, t)
            };
        }

        private static void SplitTriangle(
            int submesh,
            CutVertex v0, CutVertex v1, CutVertex v2,
            float d0, float d1, float d2,
            bool p0, bool p1, bool p2,
            MeshBuilder posBuilder,
            MeshBuilder negBuilder,
            List<CutEdge> cutEdges)
        {
            // Rotate vertices so that v0 is the lone vertex on its side
            if (p1 == p2 && p0 != p1)
            {
                // Already v0 is lone
            }
            else if (p0 == p2 && p1 != p0)
            {
                (v0, v1, v2) = (v1, v2, v0);
                (d0, d1, d2) = (d1, d2, d0);
                (p0, p1, p2) = (p1, p2, p0);
            }
            else
            {
                (v0, v1, v2) = (v2, v0, v1);
                (d0, d1, d2) = (d2, d0, d1);
                (p0, p1, p2) = (p2, p0, p1);
            }

            float t01 = d0 / (d0 - d1);
            float t02 = d0 / (d0 - d2);

            CutVertex m01 = LerpVertex(v0, v1, t01);
            CutVertex m02 = LerpVertex(v0, v2, t02);

            if (p0)
            {
                posBuilder.AddTriangle(submesh, v0, m01, m02);
                negBuilder.AddTriangle(submesh, m01, v1, v2);
                negBuilder.AddTriangle(submesh, m01, v2, m02);
                cutEdges.Add(new CutEdge { a = m01, b = m02 });
            }
            else
            {
                negBuilder.AddTriangle(submesh, v0, m01, m02);
                posBuilder.AddTriangle(submesh, m01, v1, v2);
                posBuilder.AddTriangle(submesh, m01, v2, m02);
                cutEdges.Add(new CutEdge { a = m02, b = m01 });
            }
        }

        private static void CapCutEdges(
            List<CutEdge> edges,
            Vector3 localNormal,
            int innerSubmesh,
            MeshBuilder posBuilder,
            MeshBuilder negBuilder)
        {
            List<List<CutVertex>> loops = BuildEdgeLoops(edges);

            // Build 2D basis on the cut plane for planar UV0 projection
            Vector3 tangent = Vector3.Cross(localNormal, Mathf.Abs(localNormal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 bitangent = Vector3.Cross(localNormal, tangent).normalized;

            foreach (var loop in loops)
            {
                if (loop.Count < 3) continue;

                Vector3 centerPos = Vector3.zero;
                Vector3 centerUv2 = Vector3.zero;
                for (int i = 0; i < loop.Count; i++)
                {
                    centerPos += loop[i].pos;
                    centerUv2 += loop[i].uv2;
                }
                centerPos /= loop.Count;
                centerUv2 /= loop.Count;

                // Determine loop winding relative to localNormal
                Vector3 accumNormal = Vector3.zero;
                for (int i = 0; i < loop.Count; i++)
                {
                    Vector3 a = loop[i].pos - centerPos;
                    Vector3 b = loop[(i + 1) % loop.Count].pos - centerPos;
                    accumNormal += Vector3.Cross(a, b);
                }

                bool alignsWithNormal = Vector3.Dot(accumNormal, localNormal) >= 0f;

                CutVertex posCenter = new CutVertex
                {
                    pos = centerPos,
                    normal = -localNormal,
                    uv0 = new Vector2(0.5f, 0.5f),
                    uv2 = centerUv2
                };

                CutVertex negCenter = new CutVertex
                {
                    pos = centerPos,
                    normal = localNormal,
                    uv0 = new Vector2(0.5f, 0.5f),
                    uv2 = centerUv2
                };

                for (int i = 0; i < loop.Count; i++)
                {
                    CutVertex vA = loop[i];
                    CutVertex vB = loop[(i + 1) % loop.Count];

                    Vector2 uvA = ProjectPlanarUv(vA.pos - centerPos, tangent, bitangent);
                    Vector2 uvB = ProjectPlanarUv(vB.pos - centerPos, tangent, bitangent);

                    CutVertex posA = new CutVertex { pos = vA.pos, normal = -localNormal, uv0 = uvA, uv2 = vA.uv2 };
                    CutVertex posB = new CutVertex { pos = vB.pos, normal = -localNormal, uv0 = uvB, uv2 = vB.uv2 };

                    CutVertex negA = new CutVertex { pos = vA.pos, normal = localNormal, uv0 = uvA, uv2 = vA.uv2 };
                    CutVertex negB = new CutVertex { pos = vB.pos, normal = localNormal, uv0 = uvB, uv2 = vB.uv2 };

                    if (alignsWithNormal)
                    {
                        // Positive side cap must face -localNormal
                        posBuilder.AddTriangle(innerSubmesh, posCenter, posB, posA);
                        // Negative side cap must face +localNormal
                        negBuilder.AddTriangle(innerSubmesh, negCenter, negA, negB);
                    }
                    else
                    {
                        posBuilder.AddTriangle(innerSubmesh, posCenter, posA, posB);
                        negBuilder.AddTriangle(innerSubmesh, negCenter, negB, negA);
                    }
                }
            }
        }

        private static Vector2 ProjectPlanarUv(Vector3 offset, Vector3 tangent, Vector3 bitangent)
        {
            return new Vector2(
                Vector3.Dot(offset, tangent) + 0.5f,
                Vector3.Dot(offset, bitangent) + 0.5f
            );
        }

        private static List<List<CutVertex>> BuildEdgeLoops(List<CutEdge> edges)
        {
            List<List<CutVertex>> loops = new List<List<CutVertex>>();
            bool[] used = new bool[edges.Count];
            const float epsSq = 1e-6f;

            for (int i = 0; i < edges.Count; i++)
            {
                if (used[i]) continue;
                used[i] = true;

                List<CutVertex> loop = new List<CutVertex>();
                loop.Add(edges[i].a);
                CutVertex currentEnd = edges[i].b;

                bool closed = false;
                while (!closed)
                {
                    int nextIdx = -1;
                    bool flip = false;
                    float bestDist = epsSq;

                    for (int j = 0; j < edges.Count; j++)
                    {
                        if (used[j]) continue;

                        float dA = (edges[j].a.pos - currentEnd.pos).sqrMagnitude;
                        if (dA < bestDist)
                        {
                            bestDist = dA;
                            nextIdx = j;
                            flip = false;
                        }

                        float dB = (edges[j].b.pos - currentEnd.pos).sqrMagnitude;
                        if (dB < bestDist)
                        {
                            bestDist = dB;
                            nextIdx = j;
                            flip = true;
                        }
                    }

                    if (nextIdx < 0) break;

                    used[nextIdx] = true;
                    loop.Add(currentEnd);
                    currentEnd = flip ? edges[nextIdx].a : edges[nextIdx].b;

                    if ((currentEnd.pos - loop[0].pos).sqrMagnitude < epsSq)
                    {
                        closed = true;
                    }
                }

                if (loop.Count >= 3)
                {
                    loops.Add(loop);
                }
            }

            return loops;
        }

        private static List<Vector3> ComputeFallbackUv2(Vector3[] verts, Bounds bounds)
        {
            List<Vector3> uv2 = new List<Vector3>(verts.Length);
            Vector3 ext = bounds.extents;
            float rx = Mathf.Max(ext.x, 0.001f);
            float ry = Mathf.Max(ext.y, 0.001f);
            float rz = Mathf.Max(ext.z, 0.001f);

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 p = verts[i] - bounds.center;
                uv2.Add(new Vector3(p.x / rx, p.y / ry, p.z / rz));
            }
            return uv2;
        }

        private static bool IsValidVolume(Mesh mesh, Vector3 lossyScale)
        {
            Vector3 s = Vector3.Scale(mesh.bounds.size, new Vector3(Mathf.Abs(lossyScale.x), Mathf.Abs(lossyScale.y), Mathf.Abs(lossyScale.z)));
            return s.x > 0.01f && s.y > 0.01f && s.z > 0.01f;
        }

        private static GameObject CreatePieceObject(GameObject source, Mesh newMesh, Material[] materials, string suffix)
        {
            GameObject piece = new GameObject(source.name + suffix);
            piece.layer = source.layer;
            piece.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            piece.transform.localScale = source.transform.localScale;

            MeshFilter mf = piece.AddComponent<MeshFilter>();
            mf.sharedMesh = newMesh;

            MeshRenderer mr = piece.AddComponent<MeshRenderer>();
            mr.sharedMaterials = materials;

            MeshCollider col = piece.AddComponent<MeshCollider>();
            col.convex = true;
            col.sharedMesh = newMesh;
            col.sharedMaterial = GetLowBounceMaterial();

            Rigidbody srcRb = source.GetComponent<Rigidbody>();
            Rigidbody rb = piece.AddComponent<Rigidbody>();
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearDamping = 0.4f;
            rb.angularDamping = 1.5f;

            if (srcRb != null)
            {
                MeshFilter srcMf = source.GetComponent<MeshFilter>();
                float srcVol = srcMf != null && srcMf.sharedMesh != null
                    ? VolumeOf(srcMf.sharedMesh.bounds.size)
                    : 1f;
                float newVol = VolumeOf(newMesh.bounds.size);
                float ratio = Mathf.Clamp(newVol / Mathf.Max(srcVol, 0.0001f), 0.08f, 1f);
                rb.mass = Mathf.Max(0.15f, srcRb.mass * ratio);
                rb.linearVelocity = srcRb.linearVelocity;
                rb.angularVelocity = srcRb.angularVelocity;
            }

            SliceableObject srcSlice = source.GetComponent<SliceableObject>();
            SliceableObject sliceComp = piece.AddComponent<SliceableObject>();
            if (srcSlice != null)
            {
                sliceComp.CopySettingsFrom(srcSlice);
            }

            return piece;
        }

        private static PhysicsMaterial lowBounceMat;

        private static PhysicsMaterial GetLowBounceMaterial()
        {
            if (lowBounceMat == null)
            {
                lowBounceMat = new PhysicsMaterial("LowBounceFruit")
                {
                    bounciness = 0.05f,
                    dynamicFriction = 0.75f,
                    staticFriction = 0.85f,
                    bounceCombine = PhysicsMaterialCombine.Minimum
                };
            }
            return lowBounceMat;
        }

        private static float VolumeOf(Vector3 size)
        {
            return size.x * size.y * size.z;
        }
    }
}
