using UnityEngine;

namespace Emberstep
{
    /// <summary>Loose market goods and practice equipment rock about their base when brushed by a blade.</summary>
    public sealed class StrikeProp : MonoBehaviour
    {
        Quaternion _rest;
        Vector3 _axis;
        float _age, _angle;

        // The town's movement colliders combine many props into a single box. Keep these triggers separate.
        internal static void Prepare(GameObject group)
        {
            if (group == null) return;
            foreach (Transform root in group.transform)
            {
                string name = root.name;
                if (!(name.StartsWith("Goods_") || name.StartsWith("Potted_Plants_") || name.StartsWith("Fire_Buckets_")
                    || name.StartsWith("Training_Props_") || name.StartsWith("Weapon_Rack_") || name.StartsWith("Rice_Bales_")
                    || name.StartsWith("Clutter_") || name.StartsWith("Street_Clutter_") || name.StartsWith("Street_Lamp_")
                    || name.StartsWith("Broken_Cart_") || name.StartsWith("Stone_Lantern_") || name.StartsWith("Rest_Bench_")
                    || name.StartsWith("Market_Stall_") || name.StartsWith("Tea_Stall_") || name.StartsWith("Cafe_Table_")
                    || name.StartsWith("Bamboo_Fence_") || name.StartsWith("Stone_Planter_") || name.StartsWith("Laundry_Frame_")
                    || name.StartsWith("Dye_Racks_") || name.StartsWith("Carpenter_Bench_") || name.StartsWith("Nobori_Banner_")
                    || name.StartsWith("Signpost_") || name.StartsWith("Notice_Board_") || name.StartsWith("Ema_Rack_")
                    || name.StartsWith("Sign_Hanging_") || name.StartsWith("Handcart_"))) continue;
                var meshes = root.GetComponentsInChildren<MeshFilter>();
                Bounds bounds = default;
                bool first = true;
                foreach (var part in meshes)
                {
                    if (part.sharedMesh == null) continue;
                    var b = part.sharedMesh.bounds;
                    var matrix = root.worldToLocalMatrix * part.transform.localToWorldMatrix;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 p = matrix.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x,
                            (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                        if (first) { bounds = new Bounds(p, Vector3.zero); first = false; }
                        else bounds.Encapsulate(p);
                    }
                }
                if (first) continue;
                var box = root.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = bounds.center;
                box.size = bounds.size;
                var prop = root.gameObject.AddComponent<StrikeProp>();
                prop._rest = root.localRotation;
                prop.enabled = false;
                root.gameObject.AddComponent<TownImpact>();
            }
        }

        internal void Rock(Vector3 cut, bool heavy)
        {
            _axis = Vector3.Cross(Vector3.up, transform.parent.InverseTransformDirection(cut)).normalized;
            if (_axis.sqrMagnitude < 0.1f) _axis = Vector3.right;
            _angle = heavy ? 14f : 7f;
            _age = 0f;
            enabled = true;
        }

        void Update()
        {
            _age += Time.deltaTime;
            float angle = Mathf.Sin(_age * 22f) * Mathf.Exp(-6f * _age) * _angle;
            transform.localRotation = Quaternion.AngleAxis(angle, _axis) * _rest;
            if (_age < 0.95f) return;
            transform.localRotation = _rest;
            enabled = false;
        }
    }
}
