using System.Collections.Generic;
using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.CandyArt
{
    // Fire v2 engulfing look: the burning blocks are grouped into cells, and each cell gets one big upright billboard
    // playing the Blender fire-simulation flipbook (FireMassFlipbook: billowing flames + black smoke column). The
    // billboards are wider than their cell, so neighbours overlap into one continuous wall of fire. They are the main
    // read; block shells and flame tongues only stay up close or where no fire mass covers them.
    // Budgets: a fixed number of billboards (nearest first) within a draw distance, smaller on Quest.
    public sealed partial class CandyDisasterVisuals
    {
        const int MaxFireMasses = 40, MobileMaxFireMasses = 14;
        const float FireMassDistance = 160, MobileFireMassDistance = 80;
        const float FireCell = 4.5f, FireCellHeight = 3.6f, FireDetailRange = 10;
        struct FireCluster { public Vector3Int key; public Bounds bounds; public float distanceSquared; }
        readonly Dictionary<Vector3Int, FireCluster> fireClusters = new Dictionary<Vector3Int, FireCluster>(128);
        readonly List<FireCluster> fireClusterOrder = new List<FireCluster>(128);
        readonly HashSet<Vector3Int> fireCovered = new HashSet<Vector3Int>();
        readonly List<Matrix4x4> fireMasses = new List<Matrix4x4>(MaxFireMasses);
        readonly List<Matrix4x4> visibleShells = new List<Matrix4x4>(512);
        static readonly System.Comparison<FireCluster> clusterDistanceOrder = (a, b) => a.distanceSquared.CompareTo(b.distanceSquared);
        Material fireMassMaterial;
        bool fireMassChecked;
        Vector3 fireView;

        static Vector3Int FireCellOf(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / FireCell), Mathf.FloorToInt(p.y / FireCellHeight), Mathf.FloorToInt(p.z / FireCell));

        // Groups every burning block (fireShells holds one box per burning block, at any distance) into cells.
        void BuildFireMasses()
        {
            fireMasses.Clear(); fireClusters.Clear(); fireClusterOrder.Clear(); fireCovered.Clear();
            if (!fireMassChecked)
            {
                fireMassChecked = true;
                var atlas = Resources.Load<Texture2D>("CandyScenery/FireMassFlipbook");
                var shader = Resources.Load<Shader>("CandyScenery/CandyFireBillboard");
                if (atlas && shader && shader.isSupported)
                {
                    fireMassMaterial = new Material(shader) { name = "Fire mass billboard (runtime)", enableInstancing = true };
                    fireMassMaterial.SetTexture("_FireAtlas", atlas);
                }
            }
            var camera = Services.Session?.ActiveCamera;
            if (!fireMassMaterial || !camera || fireShells.Count == 0) return;
            fireView = camera.transform.position;
            foreach (var shell in fireShells)
            {
                Vector3 centre = shell.GetColumn(3), size = shell.lossyScale;
                var key = FireCellOf(centre);
                var box = new Bounds(centre, size);
                if (fireClusters.TryGetValue(key, out var cluster)) cluster.bounds.Encapsulate(box);
                else { cluster.bounds = box; cluster.key = key; }
                fireClusters[key] = cluster;
            }
            bool mobile = Application.isMobilePlatform;
            float reach = mobile ? MobileFireMassDistance : FireMassDistance;
            foreach (var pair in fireClusters)
            {
                var cluster = pair.Value;
                cluster.distanceSquared = (cluster.bounds.center - fireView).sqrMagnitude;
                if (cluster.distanceSquared > reach * reach) continue;
                fireClusterOrder.Add(cluster);
            }
            fireClusterOrder.Sort(clusterDistanceOrder);
            int limit = mobile ? MobileMaxFireMasses : MaxFireMasses;
            foreach (var cluster in fireClusterOrder)
            {
                if (fireMasses.Count >= limit) break;
                var bounds = cluster.bounds;
                fireCovered.Add(cluster.key);
                Vector3 toCamera = Vector3.ProjectOnPlane(fireView - bounds.center, Vector3.up);
                if (toCamera.sqrMagnitude < .01f) toCamera = Vector3.back;
                toCamera.Normalize();
                // One big plume per burning area, as in the fire-v2 render (the flames billow well past the blocks);
                // wider than the cell so neighbours merge. The baked frame is 1 : 1.61 (width : height).
                float width = Mathf.Max(Mathf.Max(bounds.size.x, bounds.size.z), 2.5f) * 2.4f, height = width * 1.61f;
                // Stand the sheet on the cluster's front edge (toward the viewer) so blocks don't hide its base.
                float front = Mathf.Abs(toCamera.x) * bounds.extents.x + Mathf.Abs(toCamera.z) * bounds.extents.z;
                var bottom = new Vector3(bounds.center.x, bounds.min.y - .25f, bounds.center.z) + toCamera * (front + .3f);
                fireMasses.Add(Matrix4x4.TRS(bottom + Vector3.up * height * .5f, Quaternion.LookRotation(-toCamera, Vector3.up), new Vector3(width, height, 1)));
            }
            if (fireMasses.Count > 0 && (FireLayers & 1) != 0) DrawObjects(fireMasses, quad, fireMassMaterial);
        }

        // True when a fire mass covers this point and it is too far away for small flame detail to matter.
        bool FireMassCovers(Vector3 position) =>
            fireCovered.Count > 0 && (position - fireView).sqrMagnitude > FireDetailRange * FireDetailRange && fireCovered.Contains(FireCellOf(position));

        // Block shells only where no fire mass covers them (or up close).
        List<Matrix4x4> VisibleFireShells()
        {
            if (fireCovered.Count == 0) return fireShells;
            visibleShells.Clear();
            foreach (var shell in fireShells) if (!FireMassCovers(shell.GetColumn(3))) visibleShells.Add(shell);
            return visibleShells;
        }

        void DestroyFireMasses() { if (fireMassMaterial) Destroy(fireMassMaterial); }
    }
}
