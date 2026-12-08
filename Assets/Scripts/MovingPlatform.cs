using System;
using UnityEngine;

// 水平往返的移动平台。
// prefab 结构：SpriteRenderer + BoxCollider2D + Rigidbody2D（脚本自动设为 Kinematic），碰撞体放在根节点。
// LevelGenerator 会按缺口宽度覆写 travelDistance，Inspector 里的值只对手摆进场景的实例生效。
[RequireComponent(typeof(Rigidbody2D))]
public class MovingPlatform : MonoBehaviour
{
    [Header("水平往返总行程（世界单位，两端各占一半）")]
    public float travelDistance = 4f;
    [Header("移动速度（世界单位/秒）")]
    public float moveSpeed = 2f;
    [Header("到达端点后停留的秒数")]
    public float waitTimeAtEnds = 0.5f;

    Rigidbody2D rb;
    Vector2 origin;
    int direction = 1;
    float waitLeft;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.isKinematic = true;
        if (travelDistance <= 0f || moveSpeed <= 0f || waitTimeAtEnds < 0f)
        {
            throw new InvalidOperationException(
                "MovingPlatform: " + name + " 参数非法：travelDistance/moveSpeed 必须 > 0（当前 "
                + travelDistance + " / " + moveSpeed + "），waitTimeAtEnds 必须 >= 0（当前 " + waitTimeAtEnds + "）");
        }
        origin = rb.position;
    }

    void FixedUpdate()
    {
        if (waitLeft > 0f)
        {
            waitLeft -= Time.fixedDeltaTime;
            rb.velocity = Vector2.zero;
            return;
        }

        float step = direction * moveSpeed * Time.fixedDeltaTime;
        float halfTravel = travelDistance * 0.5f;
        if (Mathf.Abs(rb.position.x + step - origin.x) >= halfTravel)
        {
            // 到端点：钳到位、停住开始计时，下一拍折返。钳位产生的位移最多一个物理步
            // （速度 × 0.02 秒），肉眼不可见
            rb.position = new Vector2(origin.x + direction * halfTravel, rb.position.y);
            direction = -direction;
            waitLeft = waitTimeAtEnds;
            rb.velocity = Vector2.zero;
            return;
        }

        // 只用 velocity 驱动，不能用 MovePosition：Kinematic 刚体的 MovePosition 是直接
        // 挪位置、不产生速度，接触求解器眼里平台永远是静止的，摩擦带不动玩家（表现为
        // 站在平台上打滑）。velocity 会参与接触求解，玩家靠摩擦被带动。
        // 也不能 velocity 和 MovePosition 同时用：两者各自积分位移，位置来回跳（表现为闪现）
        rb.velocity = new Vector2(direction * moveSpeed, 0f);
    }
}
