using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PeakVR.UI;

/// <summary>
/// Just the looks of an item: its meshes, without any of the scripts, physics or networking that make it a real one.
/// </summary>
internal sealed class ItemModel
{
    private static readonly int Interactable = Item.PROPERTY_INTERACTABLE;
    private static readonly int Tint = Shader.PropertyToID("_Tint");

    private readonly List<Renderer> renderers = new();
    private readonly Vector3 fullScale;
    private Bounds bounds;
    private Color cooked = Color.white;
    private float glow = -1f;
    private MaterialPropertyBlock block;

    public Item Prefab { get; }
    public Transform Root { get; }

    /// <summary>Turns the item's broadest side towards whoever is looking.</summary>
    public Quaternion Turn { get; }
    /// <summary>Its longest side in world units, at full size.</summary>
    public float Size { get; }

    public ItemModel(Item prefab)
    {
        Prefab = prefab;
        Root = new GameObject("PeakVR " + prefab.name).transform;
        Object.DontDestroyOnLoad(Root.gameObject);
        fullScale = prefab.transform.localScale;

        // Only the most detailed version, or they'd all be drawn on top of each other.
        var spare = new HashSet<Renderer>(prefab.GetComponentsInChildren<LODGroup>(true).SelectMany(g => g.GetLODs().Skip(1)).SelectMany(l => l.renderers));
        bool any = false;
        foreach (Renderer source in prefab.GetComponentsInChildren<Renderer>(true))
        {
            if (spare.Contains(source) || !source.enabled || source.forceRenderingOff || !IsShown(source.transform, prefab.transform))
                continue;
            Renderer copy = source switch
            {
                SkinnedMeshRenderer skin when skin.sharedMesh => CopySkin(skin),
                MeshRenderer when source.TryGetComponent(out MeshFilter filter) && filter.sharedMesh => CopyMesh(source, filter.sharedMesh),
                _ => null
            };
            if (!copy)
                continue;
            copy.sharedMaterials = source.sharedMaterials;
            copy.gameObject.layer = source.gameObject.layer;
            copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderers.Add(copy);

            Bounds local = source is SkinnedMeshRenderer s ? s.localBounds : copy.GetComponent<MeshFilter>().sharedMesh.bounds;
            Transform space = source is SkinnedMeshRenderer { rootBone: not null } r ? r.rootBone : source.transform;
            Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix * space.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                Vector3 point = toRoot.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, corner));
                if (!any)
                    bounds = new Bounds(point, Vector3.zero);
                any = true;
                bounds.Encapsulate(point);
            }
        }

        Vector3 size = Vector3.Scale(bounds.size, fullScale);
        Size = Mathf.Max(size.x, size.y, size.z, 0.01f);
        float middle = size.x + size.y + size.z - Size - Mathf.Min(size.x, size.y, size.z);
        bool flat = Mathf.Min(size.x, size.y, size.z) < middle * 0.8f;
        Turn = flat && size.y < size.x && size.y < size.z ? Quaternion.Euler(-90f, 0f, 0f)
            : flat && size.x < size.z ? Quaternion.Euler(0f, 90f, 0f)
            : Quaternion.Euler(0f, 180f, 0f);
    }

    /// <summary>PEAK's items carry ghostly hands that show its artists where a scout's go. The game hides them.</summary>
    private static bool IsShown(Transform part, Transform root)
    {
        for (; part && part != root; part = part.parent)
        {
            if (!part.gameObject.activeSelf || part.name is "Hand_L" or "Hand_R")
                return false;
        }
        return true;
    }

    private Transform CopyPart(Transform source)
    {
        Matrix4x4 place = Prefab.transform.worldToLocalMatrix * source.localToWorldMatrix;
        Transform part = new GameObject(source.name).transform;
        part.SetParent(Root, false);
        part.SetLocalPositionAndRotation(place.GetColumn(3), place.rotation);
        part.localScale = place.lossyScale;
        return part;
    }

    private Renderer CopyMesh(Renderer source, Mesh mesh)
    {
        GameObject part = CopyPart(source.transform).gameObject;
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        return part.AddComponent<MeshRenderer>();
    }

    private Renderer CopySkin(SkinnedMeshRenderer source)
    {
        var copy = CopyPart(source.transform).gameObject.AddComponent<SkinnedMeshRenderer>();
        copy.sharedMesh = source.sharedMesh;
        copy.bones = source.bones.Select(b => b ? CopyPart(b) : Root).ToArray();
        copy.updateWhenOffscreen = true;
        return copy;
    }

    /// <summary>Puts the model where the item itself would be with this pose.</summary>
    public void Place(Vector3 position, Quaternion rotation, float scale)
    {
        bool visible = scale > 0.005f;
        if (Root.gameObject.activeSelf != visible)
            Root.gameObject.SetActive(visible);
        if (!visible)
            return;
        Root.SetPositionAndRotation(position, rotation);
        Root.localScale = fullScale * scale;
    }

    /// <summary>Where the item's origin has to be for its middle to end up at this point.</summary>
    public Vector3 CenterAt(Vector3 center, Quaternion rotation, float scale) =>
        center - rotation * (Vector3.Scale(bounds.center, fullScale) * scale);

    /// <summary>Burnt food should look burnt, and things the hand could take light up like they do in the world.</summary>
    public void Look(ItemInstanceData data, bool lit)
    {
        Color color = data != null && data.TryGetDataEntry<IntItemData>(DataEntryKey.CookedAmount, out IntItemData amount) && amount.Value > 0
            ? ItemCooking.GetCookColor(amount.Value) : Color.white;
        float light = lit ? 1f : 0f;
        if (color == cooked && light == glow)
            return;
        cooked = color;
        glow = light;
        block ??= new MaterialPropertyBlock();
        foreach (Renderer renderer in renderers)
        {
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (!materials[i])
                    continue;
                block.Clear();
                block.SetFloat(Interactable, light);
                if (materials[i].HasColor(Tint))
                    block.SetColor(Tint, materials[i].GetColor(Tint) * color);
                renderer.SetPropertyBlock(block, i);
            }
        }
    }

    public void Destroy()
    {
        if (Root)
            Object.Destroy(Root.gameObject);
    }
}
