using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelArena
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
    public sealed class VoxelRobot : MonoBehaviour
    {
        public enum Model { Blade, Ranged, Shield, Player }

        [SerializeField] private Model model;
        private const int Subdivision = 2;
        public const float VoxelSize = 0.105f / Subdivision;
        private static readonly Vector3Int Core = new(2, 26, 0);
        private static readonly Vector3 VoxelOffset = Vector3.one * (VoxelSize * 0.5f);
        private static readonly Vector3Int[] Directions =
        {
            Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down,
            new(0, 0, 1), new(0, 0, -1)
        };
        private static readonly Vector3[] Tangents =
        {
            Vector3.up, Vector3.up, Vector3.forward, Vector3.forward, Vector3.right, Vector3.right
        };

        private Dictionary<Vector3Int, int> voxels;
        private Mesh mesh;
        private Material[] materials;
        private readonly List<Vector3> meshVertices = new();
        private readonly List<Vector3> meshNormals = new();
        private readonly List<Vector4> meshHeat = new();
        private readonly List<Vector3> meshBurnColors = new();
        private readonly List<Vector3> meshFaceOffsets = new();
        private List<int>[] meshTriangles;
        private Vector3[] armorColors;
        private Material heatHalo;
        private MeshRenderer shellRenderer;
        private readonly List<(Mesh mesh, MeshRenderer renderer)> heatedFragments = new();
        private sealed class Fragment
        {
            public Rigidbody Body;
            public BoxCollider Collider;
            public Dictionary<Vector3Int, int> Cells;
            public Vector3 Center;
            public float NextCutAt;
            public bool Dirty;
        }

        private readonly List<Fragment> fragments = new();
        private const int ArmorMaterialCount = 5;
        private const int HeatLayers = 4;
        private readonly Dictionary<Vector3Int, (int layer, float startedAt)> heatByCell = new();
        private static readonly int HeatClock = Shader.PropertyToID("_HeatClock");
        private readonly Dictionary<Vector3Int, float> meltingCells = new();
        private readonly List<Vector3Int> meltedCells = new();
        private const float MeltDelay = 0.22f;
        private Mesh walkingMesh;
        private Vector3[] restVertices;
        private Vector3[] restNormals;
        private Vector3[] posedVertices;
        private Vector3[] posedNormals;
        private int[] walkParts;
        private readonly Quaternion[] walkRotations = new Quaternion[5];
        private static readonly Vector3[] WalkPivots =
        {
            Vector3.zero,
            new(-0.25f, 0.945f, 0f), new(0.30f, 0.945f, 0f),
            new(-0.37f, 1.56f, 0f), new(0.45f, 1.56f, 0f)
        };
        private bool walkPoseActive;
        private float stridePhase;
        private float strideWeight;

        internal void AnimateWalk(float speed, float delta)
        {
            strideWeight = Mathf.MoveTowards(strideWeight, Mathf.Clamp01(speed / 1.85f), delta * 6f);
            if (strideWeight == 0f)
            {
                EndWalkPose();
                return;
            }

            if (walkingMesh == null)
            {
                walkingMesh = Instantiate(mesh);
                walkingMesh.MarkDynamic();
                restVertices = mesh.vertices;
                restNormals = mesh.normals;
                posedVertices = new Vector3[restVertices.Length];
                posedNormals = new Vector3[restNormals.Length];
                walkParts = new int[restVertices.Length];
                for (int i = 0; i < walkParts.Length; i++)
                {
                    Vector3 vertex = restVertices[i];
                    if (vertex.y < 0.945f - 0.001f)
                        walkParts[i] = vertex.x < 0f ? 1 : 2;
                    else if (Mathf.Abs(vertex.x - 0.025f) > 0.295f)
                        walkParts[i] = vertex.x < 0f ? 3 : 4;
                }
                var bounds = mesh.bounds;
                bounds.Expand(1f);
                walkingMesh.bounds = bounds;
            }

            if (!walkPoseActive)
            {
                GetComponent<MeshFilter>().sharedMesh = walkingMesh;
                walkPoseActive = true;
            }

            stridePhase = Mathf.Repeat(stridePhase + speed * delta * 4.7f, Mathf.PI * 2f);
            float swing = Mathf.Sin(stridePhase) * strideWeight;
            float step = Mathf.Cos(stridePhase) * strideWeight;
            float lift = Mathf.Abs(step) * 0.025f;
            walkRotations[0] = Quaternion.identity;
            walkRotations[1] = Quaternion.Euler(swing * 26f, 0f, 0f);
            walkRotations[2] = Quaternion.Euler(-swing * 26f, 0f, 0f);
            walkRotations[3] = Quaternion.Euler(-swing * 14f, 0f, 0f);
            walkRotations[4] = Quaternion.Euler(swing * 14f, 0f, 0f);
            for (int i = 0; i < posedVertices.Length; i++)
            {
                int part = walkParts[i];
                Vector3 pivot = WalkPivots[part];
                Quaternion rotation = walkRotations[part];
                Vector3 vertex = restVertices[i];
                float footLift = part switch
                {
                    1 => Mathf.Max(0f, step),
                    2 => Mathf.Max(0f, -step),
                    _ => 0f
                };
                footLift *= 0.17f * Mathf.Clamp01((pivot.y - vertex.y) / 0.74f);
                posedVertices[i] = pivot + rotation * (vertex - pivot) + Vector3.up * (lift + footLift);
                posedNormals[i] = rotation * restNormals[i];
            }
            walkingMesh.SetVertices(posedVertices, 0, posedVertices.Length, MeshUpdateFlags.DontRecalculateBounds);
            walkingMesh.normals = posedNormals;
        }

        private void EndWalkPose()
        {
            if (walkPoseActive)
            {
                GetComponent<MeshFilter>().sharedMesh = mesh;
                walkPoseActive = false;
            }
        }

        private void Start()
        {
            if (voxels == null)
                Build(model);
        }

        public void Build(Model kind)
        {
            model = kind;
            voxels = new Dictionary<Vector3Int, int>();
            heatByCell.Clear();
            meltingCells.Clear();
            materials ??= CreateMaterials();
            var haloShader = Resources.Load<Shader>("HeatHalo");
            if (heatHalo == null && haloShader != null)
                heatHalo = new Material(haloShader);
            Box(-2, 2, 7, 12, -1, 1, 0);
            Box(-2, 2, 8, 11, -2, -2, 1);
            Box(-1, 1, 9, 10, -3, -3, 2);
            Box(-1, 1, 13, 13, 0, 0, 1);
            Box(-1, 1, 14, 17, -1, 1, 0);
            Box(-1, 1, 15, 16, -2, -2, 1);
            Box(-1, 1, 16, 16, -3, -3, 2);
            Box(-1, 1, 17, 17, -2, -2, 4);
            Box(-1, 1, 14, 14, -2, -2, 3);
            Box(-2, 2, 12, 12, -2, -2, 4);
            Box(-2, 2, 7, 7, -2, -2, 3);
            Box(-1, 1, 8, 11, 2, 2, 3);
            Box(-2, 2, 6, 6, 0, 0, 3);

            foreach (int side in new[] { -1, 1 })
            {
                int hip = side * 2;
                int arm = side * 4;
                int legMin = Mathf.Min(hip, hip + side);
                int legMax = Mathf.Max(hip, hip + side);
                Box(hip, hip, 5, 6, 0, 0, 1);
                Box(legMin, legMax, 2, 4, -1, 0, 0);
                Box(legMin, legMax, 0, 1, -2, 0, 1);
                Box(arm - 1, arm + 1, 10, 12, -1, 1, 0);
                Box(arm, arm, 7, 9, 0, 0, 1);
                Box(arm, arm, 6, 6, -1, 0, 0);
                Box(arm - 1, arm + 1, 11, 12, -2, -2, 4);
                Box(arm, arm, 9, 9, -1, -1, 3);
                Box(arm, arm, 7, 8, -1, -1, 0);
                Box(hip, hip, 4, 4, -2, -2, 4);
                Box(legMin, legMax, 0, 0, -3, -3, 3);
                Box(side * 2, side * 2, 9, 10, -2, -2, 3);
            }

            switch (kind)
            {
                case Model.Blade:
                case Model.Player:
                    Box(3, 5, 6, 6, -2, -1, 1);
                    Box(4, 4, 7, 14, -2, -2, 2);
                    Box(4, 4, 8, 12, -3, -3, 2);
                    Box(3, 5, 7, 7, -3, -2, 3);
                    Box(4, 4, 9, 14, -2, -2, 4);
                    Box(4, 4, 15, 15, -2, -2, 4);
                    break;
                case Model.Ranged:
                    Box(3, 5, 6, 8, -3, -1, 1);
                    Box(4, 4, 7, 7, -5, -4, 2);
                    Box(0, 0, 18, 19, 0, 0, 2);
                    Box(3, 5, 8, 8, -4, -3, 4);
                    Box(4, 4, 6, 6, -4, -3, 3);
                    Box(4, 4, 7, 7, -6, -6, 3);
                    break;
                case Model.Shield:
                    Box(-4, -4, 7, 9, -2, -1, 1);
                    Box(-6, -2, 5, 11, -3, -3, 1);
                    Box(-5, -3, 6, 10, -4, -4, 0);
                    Box(-4, -4, 7, 9, -5, -5, 2);
                    Box(-6, -6, 6, 10, -4, -4, 3);
                    Box(-2, -2, 6, 10, -4, -4, 3);
                    Box(-5, -3, 11, 11, -4, -4, 4);
                    Box(-5, -3, 5, 5, -4, -4, 3);
                    break;
            }
            RefreshMesh();
        }

        internal void SweepBlade(float previousHeight, float currentHeight, float halfWidth, float minDepth, float maxDepth)
        {
            int previousRow = Mathf.FloorToInt((previousHeight + VoxelOffset.y) / VoxelSize);
            int currentRow = Mathf.FloorToInt((currentHeight + VoxelOffset.y) / VoxelSize);
            bool changed = false;
            if (previousRow > currentRow)
            {
                foreach (Vector3Int cell in voxels.Keys)
                {
                    if (cell.y <= currentRow || cell.y > previousRow)
                        continue;
                    Vector3 center = (Vector3)cell * VoxelSize - VoxelOffset;
                    if (Mathf.Abs(center.x) > halfWidth || center.z < minDepth || center.z > maxDepth)
                        continue;
                    if (!meltingCells.TryAdd(cell, Time.time + MeltDelay))
                        continue;

                    RecordHeat(cell, HeatLayers);
                    for (int layer = 1; layer <= 2; layer++)
                    {
                        HeatBladeNeighbor(cell + Vector3Int.left * layer, HeatLayers - layer);
                        HeatBladeNeighbor(cell + Vector3Int.right * layer, HeatLayers - layer);
                    }
                    changed = true;
                }
            }

            meltedCells.Clear();
            foreach (var pending in meltingCells)
                if (Time.time >= pending.Value)
                    meltedCells.Add(pending.Key);
            foreach (Vector3Int melted in meltedCells)
            {
                meltingCells.Remove(melted);
                heatByCell.Remove(melted);
                voxels.Remove(melted);
                changed = true;
            }

            if (meltedCells.Count > 0)
                StartCoroutine(PlayCutSparks(meltedCells, new Plane(transform.right, transform.position), false));

            if (changed)
                RefreshMesh();
        }

        private void HeatBladeNeighbor(Vector3Int cell, int heat)
        {
            if (!voxels.ContainsKey(cell))
                return;
            RecordHeat(cell, heat);
        }

        private void RecordHeat(Vector3Int cell, int layer)
        {
            if (!heatByCell.TryGetValue(cell, out var previous) || layer > previous.layer)
                heatByCell[cell] = (layer, Time.time);
        }

        private void LateUpdate()
        {
            if (materials == null || (heatByCell.Count == 0 && heatedFragments.Count == 0))
                return;

            materials[ArmorMaterialCount].SetFloat(HeatClock, Time.time);
            if (heatHalo == null)
                return;

            heatHalo.SetFloat(HeatClock, Time.time);
            DrawHeatHalo(mesh, shellRenderer);
            for (int i = heatedFragments.Count - 1; i >= 0; i--)
            {
                var fragment = heatedFragments[i];
                if (fragment.renderer == null || fragment.mesh == null)
                    heatedFragments.RemoveAt(i);
                else
                    DrawHeatHalo(fragment.mesh, fragment.renderer);
            }
        }

        private void DrawHeatHalo(Mesh targetMesh, MeshRenderer target)
        {
            if (target == null || targetMesh == null || targetMesh.GetIndexCount(ArmorMaterialCount) == 0)
                return;

            Bounds bounds = target.bounds;
            bounds.Expand(0.2f);
            var render = new RenderParams(heatHalo) { worldBounds = bounds, layer = gameObject.layer };
            Graphics.RenderMesh(render, targetMesh, ArmorMaterialCount, target.localToWorldMatrix);
        }

        internal bool BladeVoxelsAreMelting => meltingCells.Count > 0;

        private void Box(int minX, int maxX, int minY, int maxY, int minZ, int maxZ, int material)
        {
            for (int x = minX * Subdivision; x < (maxX + 1) * Subdivision; x++)
            for (int y = StretchHeight(minY) * Subdivision; y < StretchHeight(maxY + 1) * Subdivision; y++)
            for (int z = minZ * Subdivision; z < (maxZ + 1) * Subdivision; z++)
                voxels[new Vector3Int(x, y, z)] = material;
        }

        private static int StretchHeight(int row) => row + Mathf.Clamp(row - 2, 0, 3);

        internal bool HasBody => voxels != null && voxels.ContainsKey(Core);
        internal bool HasFragments => fragments.Count > 0;

        internal void SliceFragments(Vector3 bladeStart, Vector3 bladeEnd)
        {
            const float cutRadius = 0.13f;
            foreach (Fragment fragment in fragments)
            {
                if (Time.time < fragment.NextCutAt)
                    continue;

                Bounds bounds = fragment.Collider.bounds;
                bounds.Expand(cutRadius * 2f);
                Vector3 worldBlade = bladeEnd - bladeStart;
                if (!bounds.Contains(bladeStart) &&
                    (!bounds.IntersectRay(new Ray(bladeStart, worldBlade), out float distance) || distance > worldBlade.magnitude))
                    continue;

                Transform piece = fragment.Body.transform;
                Vector3 start = piece.InverseTransformPoint(bladeStart);
                Vector3 segment = piece.InverseTransformPoint(bladeEnd) - start;
                meltedCells.Clear();
                foreach (Vector3Int cell in fragment.Cells.Keys)
                {
                    Vector3 offset = (Vector3)cell * VoxelSize - VoxelOffset - fragment.Center - start;
                    float fraction = Mathf.Clamp01(Vector3.Dot(offset, segment) / segment.sqrMagnitude);
                    if ((offset - segment * fraction).sqrMagnitude <= cutRadius * cutRadius)
                        meltedCells.Add(cell);
                }
                if (meltedCells.Count == 0)
                    continue;

                foreach (Vector3Int cell in meltedCells)
                {
                    fragment.Cells.Remove(cell);
                    heatByCell.Remove(cell);
                }
                fragment.Dirty = true;
                fragment.NextCutAt = Time.time + 0.16f;
                fragment.Body.AddForce(worldBlade.normalized * 0.85f + Vector3.up * 0.3f, ForceMode.VelocityChange);
            }
        }

        public bool Cut(Plane worldPlane, bool detachCore = false, bool requireGroundSupport = false)
        {
            if (voxels == null || voxels.Count < 2)
                return false;

            var unvisited = new HashSet<Vector3Int>(voxels.Keys);
            var remaining = new Dictionary<Vector3Int, int>();
            var detached = new List<Dictionary<Vector3Int, int>>();
            var queue = new Queue<Vector3Int>();
            while (unvisited.Count > 0)
            {
                var iterator = unvisited.GetEnumerator();
                iterator.MoveNext();
                Vector3Int seed = iterator.Current;
                bool side = worldPlane.GetSide(transform.TransformPoint((Vector3)seed * VoxelSize - VoxelOffset));
                var island = new Dictionary<Vector3Int, int>();
                unvisited.Remove(seed);
                queue.Enqueue(seed);
                while (queue.Count > 0)
                {
                    Vector3Int cell = queue.Dequeue();
                    island.Add(cell, voxels[cell]);
                    foreach (Vector3Int direction in Directions)
                    {
                        Vector3Int next = cell + direction;
                        if (unvisited.Contains(next)
                            && worldPlane.GetSide(transform.TransformPoint((Vector3)next * VoxelSize - VoxelOffset)) == side)
                        {
                            unvisited.Remove(next);
                            queue.Enqueue(next);
                        }
                    }
                }

                if (island.ContainsKey(Core))
                    remaining = island;
                else
                    detached.Add(island);
            }

            if (detached.Count == 0 || remaining.Count == 0)
                return false;

            var beforeCut = voxels;
            var cutEdge = new List<Vector3Int>();
            MarkHeat(remaining, beforeCut, cutEdge);
            foreach (var island in detached)
                MarkHeat(island, beforeCut);

            bool supported = false;
            if (requireGroundSupport)
            {
                foreach (Vector3Int cell in remaining.Keys)
                {
                    if (cell.y != 0)
                        continue;
                    supported = true;
                    break;
                }
            }

            if (detachCore || (requireGroundSupport && !supported))
            {
                detached.Add(remaining);
                remaining = new Dictionary<Vector3Int, int>();
            }

            voxels = remaining;
            RefreshMesh();
            foreach (var island in detached)
                SpawnFragment(island, worldPlane);
            if (cutEdge.Count > 0)
                StartCoroutine(PlayCutSparks(cutEdge, worldPlane));
            return true;
        }

        private void MarkHeat(Dictionary<Vector3Int, int> piece, Dictionary<Vector3Int, int> beforeCut,
            List<Vector3Int> cutEdge = null)
        {
            var queue = new Queue<(Vector3Int cell, int layer)>();
            var visited = new HashSet<Vector3Int>();
            foreach (Vector3Int cell in piece.Keys)
            {
                foreach (Vector3Int direction in Directions)
                {
                    Vector3Int neighbor = cell + direction;
                    if (piece.ContainsKey(neighbor) || !beforeCut.ContainsKey(neighbor))
                        continue;

                    visited.Add(cell);
                    cutEdge?.Add(cell);
                    queue.Enqueue((cell, HeatLayers));
                    break;
                }
            }

            while (queue.Count > 0)
            {
                var (cell, heat) = queue.Dequeue();
                RecordHeat(cell, heat);
                if (heat == 1)
                    continue;

                foreach (Vector3Int direction in Directions)
                {
                    Vector3Int neighbor = cell + direction;
                    if (piece.ContainsKey(neighbor) && visited.Add(neighbor))
                        queue.Enqueue((neighbor, heat - 1));
                }
            }
        }

        private IEnumerator PlayCutSparks(List<Vector3Int> cutEdge, Plane plane, bool flashCut = true)
        {
            int sparkCount = flashCut ? 18 : 4;
            const float duration = 0.42f;
            var effect = new GameObject("Cut sparks");
            effect.transform.SetParent(transform, true);
            effect.transform.position = plane.ClosestPointOnPlane(
                transform.TransformPoint((Vector3)cutEdge[cutEdge.Count / 2] * VoxelSize - VoxelOffset));
            Light flash = null;
            if (flashCut)
            {
                flash = effect.AddComponent<Light>();
                flash.type = LightType.Point;
                flash.color = new Color(1f, 0.63f, 0.24f);
                flash.range = 2.3f;
                flash.shadows = LightShadows.None;
            }

            var sparks = new (Transform transform, Vector3 velocity, float size)[sparkCount];
            for (int i = 0; i < sparks.Length; i++)
            {
                var cell = cutEdge[Random.Range(0, cutEdge.Count)];
                Vector3 point = transform.TransformPoint((Vector3)cell * VoxelSize - VoxelOffset);
                var chip = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chip.name = "Hot chip";
                chip.GetComponent<Collider>().enabled = false;
                chip.GetComponent<Renderer>().sharedMaterial = materials[materials.Length - 1 - i % 3];
                chip.transform.SetParent(effect.transform, true);
                chip.transform.position = plane.ClosestPointOnPlane(point);
                chip.transform.rotation = Random.rotation;
                float size = Random.Range(0.018f, 0.044f);
                chip.transform.localScale = Vector3.one * size;
                Vector3 direction = Random.insideUnitSphere * 1.5f
                    + plane.normal * ((i % 2 == 0 ? 1f : -1f) * Random.Range(0.85f, 2.4f));
                sparks[i] = (chip.transform, direction + Vector3.up * 0.75f, size);
            }

            float age = 0f;
            while (age < duration)
            {
                float t = Mathf.Clamp01(age / duration);
                if (flash != null)
                    flash.intensity = 4f * Mathf.Max(0f, 1f - t * 2.7f);
                float delta = Time.deltaTime;
                for (int i = 0; i < sparks.Length; i++)
                {
                    var spark = sparks[i];
                    spark.velocity += Vector3.down * (5f * delta);
                    spark.transform.position += spark.velocity * delta;
                    spark.transform.Rotate(260f * delta, 160f * delta, 0f);
                    spark.transform.localScale = Vector3.one * (spark.size * (1f - t * t));
                    sparks[i] = spark;
                }
                age += delta;
                yield return null;
            }
            Destroy(effect);
        }

        private void RefreshMesh()
        {
            if (walkingMesh != null)
            {
                Destroy(walkingMesh);
                walkingMesh = null;
                walkPoseActive = false;
                strideWeight = 0f;
            }
            var collider = GetComponent<MeshCollider>();
            collider.sharedMesh = null;
            if (mesh != null)
                Destroy(mesh);
            mesh = CreateMesh(voxels);
            GetComponent<MeshFilter>().sharedMesh = mesh;
            shellRenderer = GetComponent<MeshRenderer>();
            shellRenderer.sharedMaterials = materials;
            if (voxels.Count > 0)
                collider.sharedMesh = mesh;
        }

        private void SpawnFragment(Dictionary<Vector3Int, int> island, Plane plane)
        {
            Mesh fragmentMesh = CreateMesh(island);
            Vector3 center = fragmentMesh.bounds.center;
            CenterFragmentMesh(fragmentMesh, center);

            var fragment = new GameObject("Robot fragment");
            fragment.transform.SetPositionAndRotation(transform.TransformPoint(center), transform.rotation);
            fragment.transform.localScale = transform.lossyScale;
            fragment.AddComponent<MeshFilter>().sharedMesh = fragmentMesh;
            var fragmentRenderer = fragment.AddComponent<MeshRenderer>();
            fragmentRenderer.sharedMaterials = materials;
            heatedFragments.Add((fragmentMesh, fragmentRenderer));
            var collider = fragment.AddComponent<BoxCollider>();
            collider.size = fragmentMesh.bounds.size * 0.90f;
            var shellCollider = GetComponent<MeshCollider>();
            if (shellCollider.sharedMesh != null)
                Physics.IgnoreCollision(collider, shellCollider);
            var body = fragment.AddComponent<Rigidbody>();
            body.mass = Mathf.Max(0.08f, island.Count * (0.025f / (Subdivision * Subdivision * Subdivision)));
            Vector3 direction = plane.GetSide(fragment.transform.position) ? plane.normal : -plane.normal;
            body.AddForce(direction * 1.7f + Vector3.up * 0.45f, ForceMode.VelocityChange);
            body.AddTorque(Vector3.Cross(direction, Vector3.up) * 2.4f, ForceMode.VelocityChange);
            var debris = new Fragment { Body = body, Collider = collider, Cells = island, Center = center };
            fragments.Add(debris);
            StartCoroutine(BurnFragment(debris, fragmentRenderer, fragmentMesh));
        }

        private IEnumerator BurnFragment(Fragment debris, MeshRenderer renderer, Mesh fragmentMesh)
        {
            Dictionary<Vector3Int, int> island = debris.Cells;
            GameObject fragment = debris.Body.gameObject;
            const float heatDuration = 1.15f;
            float start = Time.time + 1.2f;
            var ignition = new Dictionary<Vector3Int, float>(island.Count);
            var cells = new List<Vector3Int>(island.Keys);
            foreach (Vector3Int cell in cells)
            {
                float patchDelay = (BurnOrder(cell) & 65535u) / 65535f;
                uint jitter = unchecked((uint)(cell.x * 1597334677 ^ cell.y * 381201581 ^ cell.z * 95868937));
                float voxelDelay = (jitter & 1023u) / 1023f;
                ignition[cell] = start + patchDelay * 11.6f + voxelDelay * 0.9f;
            }
            cells.Sort((a, b) => ignition[a].CompareTo(ignition[b]));

            var filter = fragment.GetComponent<MeshFilter>();
            int next = 0;
            int scheduled = 0;
            while (next < cells.Count)
            {
                float now = Time.time;
                int previousNext = next;
                int previousScheduled = scheduled;
                float ignitionCutoff = now + 0.14f;
                while (scheduled < cells.Count && ignition[cells[scheduled]] <= ignitionCutoff)
                    scheduled++;
                while (next < cells.Count && now >= ignition[cells[next]] + heatDuration)
                {
                    Vector3Int cell = cells[next++];
                    island.Remove(cell);
                    heatByCell.Remove(cell);
                }
                if (island.Count == 0)
                    break;
                if (!debris.Dirty && next == previousNext && scheduled == previousScheduled)
                {
                    yield return new WaitForSeconds(0.13f);
                    continue;
                }

                Mesh updated = CreateMesh(island, ignition, ignitionCutoff, debris.Center);
                if (debris.Dirty)
                {
                    debris.Collider.center = updated.bounds.center;
                    debris.Collider.size = updated.bounds.size * 0.90f;
                    debris.Dirty = false;
                }
                filter.sharedMesh = updated;
                // Other fragments can finish between coroutine ticks.
                int fragmentIndex = heatedFragments.FindIndex(entry => entry.renderer == renderer);
                heatedFragments[fragmentIndex] = (updated, renderer);
                Destroy(fragmentMesh);
                fragmentMesh = updated;
                yield return new WaitForSeconds(0.13f);
            }

            fragments.Remove(debris);
            heatedFragments.RemoveAll(entry => entry.renderer == renderer);
            Destroy(fragmentMesh);
            Destroy(fragment);
        }

        private static uint BurnOrder(Vector3Int cell)
        {
            // Nearby voxels share a burn patch, while patch order varies across all three axes.
            int x = Mathf.FloorToInt(cell.x / 3f);
            int y = Mathf.FloorToInt(cell.y / 3f);
            int z = Mathf.FloorToInt(cell.z / 3f);
            uint hash = unchecked((uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791));
            hash ^= hash >> 16;
            hash = unchecked(hash * 0x7feb352du);
            return hash ^ (hash >> 15);
        }

        private static void CenterFragmentMesh(Mesh fragmentMesh, Vector3 center)
        {
            var vertices = fragmentMesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] -= center;
            fragmentMesh.vertices = vertices;
            fragmentMesh.RecalculateBounds();
        }

        private Mesh CreateMesh(Dictionary<Vector3Int, int> cells, Dictionary<Vector3Int, float> ignition = null,
            float ignitionCutoff = 0f, Vector3 meshOrigin = default)
        {
            if (meshTriangles == null)
            {
                meshTriangles = new List<int>[materials.Length];
                for (int i = 0; i < meshTriangles.Length; i++)
                    meshTriangles[i] = new List<int>();

                armorColors = new Vector3[ArmorMaterialCount];
                for (int i = 0; i < armorColors.Length; i++)
                {
                    Color color = materials[i].color.linear;
                    armorColors[i] = new Vector3(color.r, color.g, color.b);
                }
            }

            meshVertices.Clear();
            meshNormals.Clear();
            meshHeat.Clear();
            meshBurnColors.Clear();
            meshFaceOffsets.Clear();
            foreach (List<int> indices in meshTriangles)
                indices.Clear();

            foreach (var entry in cells)
            {
                bool heated = heatByCell.TryGetValue(entry.Key, out var heat);
                float ignitionTime = 0f;
                bool burning = ignition != null && ignition.TryGetValue(entry.Key, out ignitionTime)
                    && ignitionTime <= ignitionCutoff;
                int materialIndex = heated || burning ? ArmorMaterialCount : entry.Value;
                Vector3 burnBase = armorColors[entry.Value];
                Vector3 heatGradient = heated ? HeatGradient(entry.Key, heat.layer, heat.startedAt) : Vector3.zero;
                var vertexHeat = new Vector4(heatGradient.x, heatGradient.y, heatGradient.z, burning ? ignitionTime : 0f);
                for (int i = 0; i < Directions.Length; i++)
                {
                    Vector3Int direction = Directions[i];
                    Vector3Int neighbor = entry.Key + direction;
                    if (cells.ContainsKey(neighbor))
                        continue;

                    Vector3 normal = direction;
                    Vector3 u = Tangents[i];
                    Vector3 v = Vector3.Cross(normal, u);
                    Vector3 center = ((Vector3)entry.Key + normal * 0.5f) * VoxelSize - VoxelOffset - meshOrigin;
                    int first = meshVertices.Count;
                    for (int vertex = 0; vertex < 4; vertex++)
                    {
                        float horizontal = vertex == 0 || vertex == 3 ? -1f : 1f;
                        float vertical = vertex < 2 ? -1f : 1f;
                        Vector3 offset = (u * horizontal + v * vertical) * (VoxelSize * 0.5f);
                        meshVertices.Add(center + offset);
                        meshNormals.Add(normal);
                        meshFaceOffsets.Add(offset);
                        meshHeat.Add(vertexHeat);
                        meshBurnColors.Add(burnBase);
                    }
                    var indices = meshTriangles[materialIndex];
                    indices.Add(first);
                    indices.Add(first + 1);
                    indices.Add(first + 2);
                    indices.Add(first);
                    indices.Add(first + 2);
                    indices.Add(first + 3);
                }
            }

            var result = new Mesh
            {
                name = "Voxel shell",
                indexFormat = meshVertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
                subMeshCount = meshTriangles.Length
            };
            result.SetVertices(meshVertices);
            result.SetNormals(meshNormals);
            result.SetUVs(0, meshFaceOffsets);
            result.SetUVs(1, meshHeat);
            result.SetUVs(2, meshBurnColors);
            for (int i = 0; i < meshTriangles.Length; i++)
                result.SetTriangles(meshTriangles[i], i, false);
            result.RecalculateBounds();
            return result;
        }

        private static Vector3 HeatGradient(Vector3Int cell, int layer, float startedAt)
        {
            uint hash = unchecked((uint)(cell.x * 73856093 ^ cell.y * 19349663 ^ cell.z * 83492791));
            hash ^= hash >> 16;
            hash = unchecked(hash * 0x7feb352du);
            hash ^= hash >> 15;
            float variation = (hash & 1023u) / 1023f;
            float initialHeat = layer switch
            {
                4 => Mathf.Lerp(0.86f, 1f, variation),
                3 => Mathf.Lerp(0.34f, 0.83f, variation),
                2 => Mathf.Lerp(0.21f, 0.65f, variation),
                _ => Mathf.Lerp(0.13f, 0.43f, variation)
            };
            return new Vector3(initialHeat, startedAt, variation);
        }

        private Material[] CreateMaterials()
        {
            Shader shader = Resources.Load<Material>("ArenaLit")?.shader
                ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Color armor = model switch
            {
                Model.Blade => new Color32(25, 82, 229, 255),
                Model.Ranged => new Color32(16, 158, 218, 255),
                Model.Player => new Color32(209, 31, 51, 255),
                _ => new Color32(140, 81, 220, 255)
            };
            return new[]
            {
                new Material(shader) { color = armor },
                new Material(shader) { color = new Color32(30, 43, 64, 255) },
                new Material(shader) { color = new Color32(182, 198, 219, 255) },
                new Material(shader) { color = new Color32(100, 126, 158, 255) },
                new Material(shader) { color = Color.Lerp(armor, new Color32(229, 248, 255, 255), 0.44f) },
                new Material(Resources.Load<Shader>("HeatedVoxel") ?? shader),
                HeatMaterial(shader, new Color32(239, 85, 10, 255), 0.34f),
                HeatMaterial(shader, new Color32(255, 188, 23, 255), 0.70f),
                HeatMaterial(shader, new Color32(255, 244, 211, 255), 2.1f)
            };
        }

        private static Material HeatMaterial(Shader shader, Color color, float emission)
        {
            var material = new Material(shader) { color = color };
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * emission);
            return material;
        }

        private void OnDestroy()
        {
            if (walkingMesh != null)
                Destroy(walkingMesh);
            if (heatHalo != null)
                Destroy(heatHalo);
            if (mesh != null)
                Destroy(mesh);
            foreach (Fragment fragment in fragments)
                if (fragment.Body != null)
                    Destroy(fragment.Body.gameObject);
            foreach (var fragment in heatedFragments)
                if (fragment.mesh != null)
                    Destroy(fragment.mesh);
            if (materials != null)
                foreach (Material material in materials)
                    Destroy(material);
        }
    }
}
