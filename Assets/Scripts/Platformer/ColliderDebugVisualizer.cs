using System.Collections.Generic;
using UnityEngine;

// 运行时把场景里所有 Collider2D 的轮廓画到 Game / Scene 视图，方便调碰撞。
// 用法：挂到场景任意物体（如 Camera）上，Game 视图工具栏打开 Gizmos 开关，F9 切换显示。
// 注意：Debug.DrawLine 不依赖 URP 渲染管线，但 Game 视图必须开 Gizmos 才可见。
public class ColliderDebugVisualizer : MonoBehaviour
{
    const int CircleSegments = 24;
    const int ArcSegments = 12;

    bool showColliders = true;

    void LateUpdate()
    {
        if (Input.GetKeyDown(KeyCode.F9))
            showColliders = !showColliders;
        if (!showColliders)
            return;

        Collider2D[] colliders = FindObjectsByType<Collider2D>(FindObjectsSortMode.None);
        foreach (Collider2D c in colliders)
            Draw(c);
    }

    // 绿色 = 实体碰撞体，黄色 = Trigger
    static void Draw(Collider2D c)
    {
        Color color = c.isTrigger ? Color.yellow : Color.green;
        if (c is BoxCollider2D box)
            DrawBox(box, color);
        else if (c is CircleCollider2D circle)
            DrawCircle(circle, color);
        else if (c is CapsuleCollider2D capsule)
            DrawCapsule(capsule, color);
        else if (c is PolygonCollider2D polygon)
            DrawPath(polygon.transform, polygon.GetPath(0), true, color);
        else if (c is EdgeCollider2D edge)
            DrawPath(edge.transform, edge.points, false, color);
        else if (c is CompositeCollider2D composite)
            DrawComposite(composite, color);
        // TilemapCollider2D 不暴露路径；关卡生成已经给它配了 CompositeCollider2D，走上面分支
    }

    static void DrawBox(BoxCollider2D box, Color color)
    {
        Vector2 half = box.size * 0.5f;
        Vector2 o = box.offset;
        Transform t = box.transform;
        Vector3 bl = t.TransformPoint(o + new Vector2(-half.x, -half.y));
        Vector3 br = t.TransformPoint(o + new Vector2(half.x, -half.y));
        Vector3 tr = t.TransformPoint(o + new Vector2(half.x, half.y));
        Vector3 tl = t.TransformPoint(o + new Vector2(-half.x, half.y));
        Debug.DrawLine(bl, br, color);
        Debug.DrawLine(br, tr, color);
        Debug.DrawLine(tr, tl, color);
        Debug.DrawLine(tl, bl, color);
    }

    static void DrawCircle(CircleCollider2D circle, Color color)
    {
        Transform t = circle.transform;
        Vector2 prev = circle.offset + Vector2.right * circle.radius;
        for (int i = 1; i <= CircleSegments; i++)
        {
            float angle = i / (float)CircleSegments * Mathf.PI * 2f;
            Vector2 next = circle.offset + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * circle.radius;
            Debug.DrawLine(t.TransformPoint(prev), t.TransformPoint(next), color);
            prev = next;
        }
    }

    static void DrawCapsule(CapsuleCollider2D capsule, Color color)
    {
        Transform t = capsule.transform;
        Vector2 size = capsule.size;
        float radius = Mathf.Min(size.x, size.y) * 0.5f;
        // 胶囊 = 中间矩形 + 两端圆帽；直线段只在矩形部分的两条对边
        bool vertical = capsule.direction == CapsuleDirection2D.Vertical;
        Vector2 rectHalf = vertical
            ? new Vector2(size.x * 0.5f, size.y * 0.5f - radius)
            : new Vector2(size.x * 0.5f - radius, size.y * 0.5f);
        Vector2 o = capsule.offset;

        if (vertical)
        {
            DrawSegment(t, o + new Vector2(-rectHalf.x, -rectHalf.y), o + new Vector2(-rectHalf.x, rectHalf.y), color);
            DrawSegment(t, o + new Vector2(rectHalf.x, -rectHalf.y), o + new Vector2(rectHalf.x, rectHalf.y), color);
            DrawArc(t, o + new Vector2(0f, rectHalf.y), rectHalf.x, 0f, Mathf.PI, color);
            DrawArc(t, o + new Vector2(0f, -rectHalf.y), rectHalf.x, Mathf.PI, 2f * Mathf.PI, color);
        }
        else
        {
            DrawSegment(t, o + new Vector2(-rectHalf.x, -rectHalf.y), o + new Vector2(rectHalf.x, -rectHalf.y), color);
            DrawSegment(t, o + new Vector2(-rectHalf.x, rectHalf.y), o + new Vector2(rectHalf.x, rectHalf.y), color);
            DrawArc(t, o + new Vector2(rectHalf.x, 0f), rectHalf.y, -Mathf.PI * 0.5f, Mathf.PI * 0.5f, color);
            DrawArc(t, o + new Vector2(-rectHalf.x, 0f), rectHalf.y, Mathf.PI * 0.5f, Mathf.PI * 1.5f, color);
        }
    }

    static void DrawComposite(CompositeCollider2D composite, Color color)
    {
        var points = new List<Vector2>();
        for (int i = 0; i < composite.pathCount; i++)
        {
            composite.GetPath(i, points);
            DrawPath(composite.transform, points.ToArray(), true, color);
        }
    }

    static void DrawPath(Transform t, Vector2[] points, bool closed, Color color)
    {
        for (int i = 0; i < points.Length - 1; i++)
            DrawSegment(t, points[i], points[i + 1], color);
        if (closed && points.Length > 2)
            DrawSegment(t, points[points.Length - 1], points[0], color);
    }

    static void DrawSegment(Transform t, Vector2 a, Vector2 b, Color color)
    {
        Debug.DrawLine(t.TransformPoint(a), t.TransformPoint(b), color);
    }

    static void DrawArc(Transform t, Vector2 center, float radius, float from, float to, Color color)
    {
        Vector2 prev = center + new Vector2(Mathf.Cos(from), Mathf.Sin(from)) * radius;
        for (int i = 1; i <= ArcSegments; i++)
        {
            float angle = Mathf.Lerp(from, to, i / (float)ArcSegments);
            Vector2 next = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            DrawSegment(t, prev, next, color);
            prev = next;
        }
    }
}
