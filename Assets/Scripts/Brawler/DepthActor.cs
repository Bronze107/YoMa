using System;
using UnityEngine;

// 深度坐标（z）的持有者：X/Y 归 Rigidbody2D 物理管，z 不进物理——深度轴上没有
// 碰撞体，卷轴的"前后"只影响遮挡顺序和命中判定。z 的改动只走 SetDepth/MoveDepth，
// 谁推动深度谁调用；读方走 Depth 只读属性。深度到屏幕的视觉映射（抬高+排序）
// 也只在本组件里算，别处不要复刻这条公式，否则两处斜率悄悄走样没人发现
public class DepthActor : MonoBehaviour
{
    [Header("视觉")]
    // SpriteRenderer 所在的视觉子节点。偏移和排序都作用在它身上，不碰根节点：
    // 根节点的 y 是跳跃高度，和深度视觉位移混在一起，跳起来整个人会沉进地面
    public Transform visual;
    // 深度每 +1 视觉上移多少：往屏幕深处走 = 往画面上方挪，用斜率伪造 3/4 视角
    public float visualYPerDepth = 0.5f;
    // 深度初始值，Inspector 里调；木桩排前后就靠它
    public float startDepth = 0f;

    public float Depth { get; private set; }

    // 视觉节点的渲染器，归本组件持有：朝向翻转、受击闪白等外观改动都从这里拿，
    // 调用方不各自 GetComponent 一份
    public SpriteRenderer VisualRenderer { get; private set; }

    void Awake()
    {
        if (visual == null)
        {
            throw new InvalidOperationException(
                "DepthActor: " + name + " 未指定 visual，请在 Inspector 里把 SpriteRenderer 所在的 Visual 子节点拖给 Visual 字段");
        }
        VisualRenderer = visual.GetComponent<SpriteRenderer>();
        if (VisualRenderer == null)
        {
            throw new InvalidOperationException(
                "DepthActor: " + name + " 的 visual 节点缺少 SpriteRenderer，遮挡排序无法设置");
        }
        Depth = startDepth;
        ApplyVisual();
    }

    // 本帧的深度位移，正方向 = 向屏幕深处
    public void MoveDepth(float delta)
    {
        if (delta == 0f)
        {
            return;
        }
        Depth += delta;
        ApplyVisual();
    }

    // 深度一次性定死：弹丸这种出生即定深度、之后不再动的实体用它；走深度的用 MoveDepth
    public void SetDepth(float depth)
    {
        Depth = depth;
        ApplyVisual();
    }

    void ApplyVisual()
    {
        Vector3 localPosition = visual.localPosition;
        visual.localPosition = new Vector3(localPosition.x, Depth * visualYPerDepth, localPosition.z);
        // 越深序号越小、画在后面。放大 100 倍取整：相邻身位的深度差不到 1，
        // 直接取整会抢同一个序号、遮挡关系乱跳
        VisualRenderer.sortingOrder = -Mathf.RoundToInt(Depth * 100f);
    }
}
