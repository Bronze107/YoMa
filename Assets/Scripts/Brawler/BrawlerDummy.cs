using System;
using UnityEngine;

// 测试木桩：受击掉血 + 闪白 + 头顶血量数字，验证近战/远程的命中和深度过滤。
// 不会动也不会还手，血量归零后留在原地继续挨打，方便反复试手感
[RequireComponent(typeof(DepthActor))]
public class BrawlerDummy : MonoBehaviour
{
    public float maxHealth = 100f;
    // 受击闪白持续秒数
    public float flashDuration = 0.1f;

    [Header("运行时状态（只读，方便调试看数）")]
    public float health;

    // 命中判定读深度走这里，调用方不直接摸 DepthActor
    public float Depth
    {
        get { return depthActor.Depth; }
    }

    DepthActor depthActor;
    // 视觉节点的渲染器。放在 Start 里取而不是 Awake：DepthActor 的 VisualRenderer
    // 在它自己的 Awake 里初始化，两个 Awake 的先后顺序 Unity 不保证
    SpriteRenderer visualRenderer;
    Color normalColor;
    float flashTimeLeft;

    void Awake()
    {
        depthActor = GetComponent<DepthActor>();
        if (maxHealth <= 0f || flashDuration < 0f)
        {
            throw new InvalidOperationException(
                "BrawlerDummy: " + name + " 的 maxHealth 必须 > 0、flashDuration 必须 >= 0（当前 "
                + maxHealth + " / " + flashDuration + "）");
        }
        health = maxHealth;
    }

    void Start()
    {
        visualRenderer = depthActor.VisualRenderer;
        normalColor = visualRenderer.color;
    }

    void Update()
    {
        if (flashTimeLeft <= 0f)
        {
            return;
        }
        flashTimeLeft -= Time.deltaTime;
        visualRenderer.color = (flashTimeLeft > 0f) ? Color.white : normalColor;
    }

    public void TakeDamage(float amount)
    {
        if (amount <= 0f)
        {
            // 调用方传参错误，不是可恢复的运行时状态，直接掀桌
            throw new InvalidOperationException(
                "BrawlerDummy: " + name + " TakeDamage 的 amount 必须 > 0（当前 " + amount + "）");
        }
        health = Mathf.Max(0f, health - amount);
        flashTimeLeft = flashDuration;
        Debug.Log("BrawlerDummy: " + name + " 受到 " + amount + " 伤害，剩余 " + health);
    }

    // 血量数字跟随头顶。OnGUI 的 y 轴从顶部起算，要翻转。
    // 同 BrawlerPlayer.OnGUI：锚视觉节点才跟得住深度偏移
    void OnGUI()
    {
        // 标签画不出来不该抛异常：没配 MainCamera 或相机已销毁都直接跳过
        Camera mainCamera = Camera.main;
        if (mainCamera == null)
        {
            return;
        }
        Vector3 screenPos = mainCamera.WorldToScreenPoint(depthActor.visual.position + Vector3.up * 1.2f);
        GUI.Label(new Rect(screenPos.x + 10f, Screen.height - screenPos.y, 120f, 24f),
            "HP " + health.ToString("F0") + "  z " + Depth.ToString("F2"));
    }
}
