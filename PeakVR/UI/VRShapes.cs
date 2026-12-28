using UnityEngine;
using UnityEngine.Rendering;

namespace PeakVR.UI;

/// <summary>The few flat shapes PeakVR draws itself, so the mod needs no art files.</summary>
internal static class VRShapes
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    /// <summary>Transparent, unlit, and tinted by vertex colour. PEAK ships it for its sprites.</summary>
    public static Material CreateMaterial() => new(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.HideAndDontSave };

    public static MeshRenderer Create(string name, Mesh mesh, Transform parent, int layer, int order)
    {
        var shape = new GameObject(name) { layer = layer };
        shape.transform.SetParent(parent, false);
        shape.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = shape.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = CreateMaterial();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sortingOrder = order;
        renderer.enabled = false;
        return renderer;
    }

    /// <summary>Shows the shape in this colour, or hides it when the colour is see-through.</summary>
    public static void Tint(MeshRenderer renderer, Color color)
    {
        renderer.enabled = color.a > 0.003f;
        if (renderer.enabled)
            renderer.sharedMaterial.SetColor(ColorId, color);
    }

    /// <summary>A filled circle, one unit in radius.</summary>
    public static Mesh Disc(int segments = 48)
    {
        var vertices = new Vector3[segments + 1];
        var uvs = new Vector2[segments + 1];
        var colors = new Color[segments + 1];
        var triangles = new int[segments * 3];
        uvs[0] = Vector2.one * 0.5f;
        colors[0] = Color.white;
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            var edge = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            vertices[i + 1] = edge;
            uvs[i + 1] = Vector2.one * 0.5f + edge * 0.5f;
            colors[i + 1] = Color.white;
            triangles[i * 3] = 0;
            triangles[i * 3 + 1] = 1 + (i + 1) % segments;
            triangles[i * 3 + 2] = 1 + i;
        }
        return new Mesh { name = "PeakVR Disc", vertices = vertices, uv = uvs, colors = colors, triangles = triangles };
    }

    /// <summary>A flat rectangle, one unit from the middle to each side.</summary>
    public static Mesh Rectangle() => new()
    {
        name = "PeakVR Rectangle",
        vertices = new[] { new Vector3(-1f, -1f), new Vector3(-1f, 1f), new Vector3(1f, 1f), new Vector3(1f, -1f) },
        uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
        colors = new[] { Color.white, Color.white, Color.white, Color.white },
        triangles = new[] { 0, 1, 2, 0, 2, 3 }
    };

    /// <summary>A cube with faint sides and solid edges, one unit from the middle to each side.</summary>
    public static Mesh Box(float edge = 0.07f, float side = 0.4f)
    {
        var vertices = new Vector3[6 * 12];
        var colors = new Color[vertices.Length];
        var triangles = new int[6 * 30];
        int v = 0, t = 0;
        foreach (Vector3 normal in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
        {
            Quaternion face = Quaternion.LookRotation(normal, Mathf.Abs(normal.y) > 0.5f ? Vector3.forward : Vector3.up);
            int start = v;
            // The corners three times over: the outside of the edge, its inside, and the faint middle.
            for (int ring = 0; ring < 3; ring++)
            {
                float size = ring == 0 ? 1f : 1f - edge * 2f;
                for (int corner = 0; corner < 4; corner++)
                {
                    vertices[v] = face * new Vector3(corner is 0 or 1 ? -size : size, corner is 0 or 3 ? -size : size, 1f);
                    colors[v++] = new Color(1f, 1f, 1f, ring == 2 ? side : 1f);
                }
            }
            for (int corner = 0; corner < 4; corner++)
            {
                int next = (corner + 1) % 4;
                int a = start + corner, b = start + next, c = a + 4, d = b + 4;
                triangles[t++] = a; triangles[t++] = b; triangles[t++] = d;
                triangles[t++] = a; triangles[t++] = d; triangles[t++] = c;
            }
            triangles[t++] = start + 8; triangles[t++] = start + 9; triangles[t++] = start + 10;
            triangles[t++] = start + 8; triangles[t++] = start + 10; triangles[t++] = start + 11;
        }
        var box = new Mesh { name = "PeakVR Box", vertices = vertices, colors = colors, triangles = triangles };
        box.RecalculateBounds();
        return box;
    }

    /// <summary>A dark surround with a soft round hole, one unit in radius.</summary>
    public static Mesh Surround(int segments = 48)
    {
        float[] radii = { 1f, 1.35f, 14f };
        float[] alphas = { 0f, 1f, 1f };
        var vertices = new Vector3[segments * 3];
        var colors = new Color[segments * 3];
        var triangles = new int[segments * 12];
        int t = 0;
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            for (int ring = 0; ring < 3; ring++)
            {
                vertices[i * 3 + ring] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radii[ring];
                colors[i * 3 + ring] = new Color(1f, 1f, 1f, alphas[ring]);
            }

            int next = (i + 1) % segments;
            for (int ring = 0; ring < 2; ring++)
            {
                int a = i * 3 + ring, b = a + 1, c = next * 3 + ring, d = c + 1;
                triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
            }
        }
        return new Mesh { name = "PeakVR Surround", vertices = vertices, colors = colors, triangles = triangles };
    }
}
