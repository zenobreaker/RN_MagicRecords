using UnityEngine;

/// <summary>
/// 버스터샷 이펙트용 절차 메시(구, 반구, 쿼드)를 한 번만 만들어 공유한다.
/// UV.x = 둘레(0~1), UV.y = 아래(0) ~ 위(1). 반구는 바닥(UV.y = 0)이 원점 높이에 놓인다.
/// </summary>
public static class BusterShotMeshes
{
    private const int Segments = 32;
    private const int Rings = 16;

    private static Mesh sphere;
    private static Mesh hemisphere;
    private static Mesh quad;

    /// <summary>반지름 1, 원점 중심 구.</summary>
    public static Mesh Sphere
    {
        get
        {
            if (sphere == null)
            {
                sphere = BuildSphere("BusterShotSphere", -Mathf.PI * 0.5f, Mathf.PI * 0.5f, Rings);
            }

            return sphere;
        }
    }

    /// <summary>반지름 1, 바닥이 원점 높이인 위쪽 반구 (바닥면 없음).</summary>
    public static Mesh Hemisphere
    {
        get
        {
            if (hemisphere == null)
            {
                hemisphere = BuildSphere("BusterShotHemisphere", 0f, Mathf.PI * 0.5f, Rings / 2);
            }

            return hemisphere;
        }
    }

    /// <summary>한 변 1, XY 평면 쿼드 (UV 0~1).</summary>
    public static Mesh Quad
    {
        get
        {
            if (quad == null)
            {
                quad = BuildQuad();
            }

            return quad;
        }
    }

    private static Mesh BuildSphere(string meshName, float minLatitude, float maxLatitude, int ringCount)
    {
        int columns = Segments + 1;
        int rows = ringCount + 1;
        Vector3[] vertices = new Vector3[columns * rows];
        Vector3[] normals = new Vector3[vertices.Length];
        Vector2[] uvs = new Vector2[vertices.Length];
        Color[] colors = new Color[vertices.Length];

        for (int row = 0; row < rows; row++)
        {
            float v = row / (float)ringCount;
            float latitude = Mathf.Lerp(minLatitude, maxLatitude, v);
            float y = Mathf.Sin(latitude);
            float ringRadius = Mathf.Cos(latitude);

            for (int column = 0; column < columns; column++)
            {
                float u = column / (float)Segments;
                float angle = u * Mathf.PI * 2f;
                Vector3 position = new Vector3(Mathf.Cos(angle) * ringRadius, y, Mathf.Sin(angle) * ringRadius);
                int index = row * columns + column;
                vertices[index] = position;
                normals[index] = position.normalized;
                uvs[index] = new Vector2(u, v);
                colors[index] = Color.white;
            }
        }

        int[] triangles = new int[Segments * ringCount * 6];
        int t = 0;
        for (int row = 0; row < ringCount; row++)
        {
            for (int column = 0; column < Segments; column++)
            {
                int a = row * columns + column;
                int b = a + columns;
                triangles[t] = a;
                triangles[t + 1] = b;
                triangles[t + 2] = a + 1;
                triangles[t + 3] = a + 1;
                triangles[t + 4] = b;
                triangles[t + 5] = b + 1;
                t += 6;
            }
        }

        Mesh mesh = new Mesh();
        mesh.name = meshName;
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.colors = colors;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildQuad()
    {
        Mesh mesh = new Mesh();
        mesh.name = "BusterShotQuad";
        mesh.vertices = new Vector3[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f)
        };
        mesh.normals = new Vector3[]
        {
            Vector3.back,
            Vector3.back,
            Vector3.back,
            Vector3.back
        };
        mesh.uv = new Vector2[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f)
        };
        mesh.colors = new Color[]
        {
            Color.white,
            Color.white,
            Color.white,
            Color.white
        };
        mesh.triangles = new int[]
        {
            0, 2, 1,
            2, 3, 1
        };
        mesh.RecalculateBounds();
        return mesh;
    }
}
