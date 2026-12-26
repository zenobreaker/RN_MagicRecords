using UnityEngine;

/// <summary>
/// 머즐 플래시용 절차 메시를 한 번만 만들어 공유한다. 모든 메시는 +Z가 총구 앞 방향이다.
/// Petals: Z축을 따라 뻗은 불꽃 꽃잎 4장 (길이 1, 최대 폭 약 0.5). UV.x = 폭, UV.y = 0 총구 ~ 1 끝.
/// Star: XY 평면의 8각 별 (반지름 0.5). UV는 중심 0.5 기준 극좌표.
/// Quad: XY 평면 쿼드 (한 변 1). UV 0~1.
/// </summary>
public static class MuzzleFlashMeshes
{
    private const int PetalCount = 4;
    private const int StarPoints = 8;

    // 꽃잎 길이 방향 단면 (z, 반폭)
    private static readonly float[] ProfileZ = new float[] { 0f, 0.06f, 0.22f, 0.45f, 0.72f, 1f };
    private static readonly float[] ProfileHalfWidth = new float[] { 0.05f, 0.16f, 0.25f, 0.22f, 0.12f, 0f };

    private static Mesh petals;
    private static Mesh star;
    private static Mesh quad;

    public static Mesh Petals
    {
        get
        {
            if (petals == null)
            {
                petals = BuildPetals();
            }

            return petals;
        }
    }

    public static Mesh Star
    {
        get
        {
            if (star == null)
            {
                star = BuildStar();
            }

            return star;
        }
    }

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

    private static Mesh BuildPetals()
    {
        int rows = ProfileZ.Length;
        int columns = 3;
        int perPetal = rows * columns;
        Vector3[] vertices = new Vector3[perPetal * PetalCount];
        Vector2[] uvs = new Vector2[vertices.Length];
        int[] triangles = new int[(rows - 1) * (columns - 1) * 6 * PetalCount];
        int t = 0;

        for (int p = 0; p < PetalCount; p++)
        {
            float angle = Mathf.PI * p / PetalCount;
            Vector3 side = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            int offset = p * perPetal;

            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    float across = column / (float)(columns - 1);
                    float signedAcross = across * 2f - 1f;
                    Vector3 position = new Vector3(0f, 0f, ProfileZ[row]) + side * (signedAcross * ProfileHalfWidth[row]);
                    int index = offset + row * columns + column;
                    vertices[index] = position;
                    uvs[index] = new Vector2(across, ProfileZ[row]);
                }
            }

            for (int row = 0; row < rows - 1; row++)
            {
                for (int column = 0; column < columns - 1; column++)
                {
                    int a = offset + row * columns + column;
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
        }

        return CreateMesh("MuzzleFlashPetals", vertices, uvs, triangles);
    }

    private static Mesh BuildStar()
    {
        int pointCount = StarPoints * 2;
        Vector3[] vertices = new Vector3[pointCount + 1];
        Vector2[] uvs = new Vector2[vertices.Length];
        int[] triangles = new int[pointCount * 3];

        vertices[0] = Vector3.zero;
        uvs[0] = new Vector2(0.5f, 0.5f);
        for (int i = 0; i < pointCount; i++)
        {
            float angle = Mathf.PI * 2f * i / pointCount;
            float radius = i % 2 == 0 ? 0.5f : 0.2f;
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            vertices[i + 1] = new Vector3(direction.x, direction.y, 0f) * radius;

            // 별 끝도 형태가 보이도록 셰이더 기준 반지름 0.8(UV 0.4), 오목한 곳은 0.6(UV 0.3). 1이면 완전히 어두움
            float uvRadius = i % 2 == 0 ? 0.4f : 0.3f;
            uvs[i + 1] = new Vector2(0.5f, 0.5f) + direction * uvRadius;
        }

        for (int i = 0; i < pointCount; i++)
        {
            triangles[i * 3] = 0;
            triangles[i * 3 + 1] = (i + 1) % pointCount + 1;
            triangles[i * 3 + 2] = i + 1;
        }

        return CreateMesh("MuzzleFlashStar", vertices, uvs, triangles);
    }

    private static Mesh BuildQuad()
    {
        Vector3[] vertices = new Vector3[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f)
        };
        Vector2[] uvs = new Vector2[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f)
        };
        int[] triangles = new int[]
        {
            0, 2, 1,
            2, 3, 1
        };
        return CreateMesh("MuzzleFlashQuad", vertices, uvs, triangles);
    }

    private static Mesh CreateMesh(string meshName, Vector3[] vertices, Vector2[] uvs, int[] triangles)
    {
        Mesh mesh = new Mesh();
        mesh.name = meshName;
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
