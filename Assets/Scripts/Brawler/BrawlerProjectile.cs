using System;
using UnityEngine;

// 弹丸：沿水平方向匀速直飞、深度固定不变，撞到深度差在 zReach 内的木桩就掉血、
// 随即自毁。命中走手动重叠检测而不是触发器回调：深度过滤是命中判定的一部分，
// 自己做一眼能看完。代价是预制体的碰撞体只当命中框的尺寸探针，必须勾 Is Trigger，
// 否则它会被玩家刚体当成墙撞上。
// 深度视觉（抬高/排序）由 DepthActor 统一负责：碰撞体留在根节点的物理高度，
// 只有 Visual 子节点按深度抬高——命中框要是跟着视觉抬走，就和木桩的碰撞体对不齐了
[RequireComponent(typeof(DepthActor))]
public class BrawlerProjectile : MonoBehaviour
{
    [Header("运行时由 Weapon 赋值")]
    public int direction = 1;
    public float speed;
    public float damage;
    public float lifeTime;
    public float zReach;
    public LayerMask hitMask = ~0;

    Collider2D ownCollider;
    DepthActor depthActor;

    void Start()
    {
        depthActor = GetComponent<DepthActor>();
        ownCollider = GetComponent<Collider2D>();
        if (ownCollider == null || !ownCollider.isTrigger)
        {
            throw new InvalidOperationException(
                "BrawlerProjectile: " + name + " 需要触发器碰撞体（Collider2D 的 Is Trigger 勾上），"
                + "它只当命中框的尺寸探针；不勾会被玩家刚体当成墙撞上");
        }
        if (direction == 0 || speed <= 0f || damage <= 0f || lifeTime <= 0f || zReach < 0f)
        {
            throw new InvalidOperationException(
                "BrawlerProjectile: " + name + " 运行时赋值非法：direction 不能为 0，"
                + "speed/damage/lifeTime 必须 > 0，zReach 必须 >= 0（当前 " + direction + " / " + speed
                + " / " + damage + " / " + lifeTime + " / " + zReach + "）");
        }
    }

    void Update()
    {
        transform.position += new Vector3(direction * speed * Time.deltaTime, 0f, 0f);
        lifeTime -= Time.deltaTime;
        if (lifeTime <= 0f)
        {
            Destroy(gameObject);
            return;
        }
        CheckHit();
    }

    void CheckHit()
    {
        Bounds bounds = ownCollider.bounds;
        Collider2D[] hits = Physics2D.OverlapBoxAll(bounds.center, bounds.size, 0f, hitMask);
        foreach (Collider2D hit in hits)
        {
            BrawlerDummy dummy = hit.GetComponentInParent<BrawlerDummy>();
            if (dummy == null)
            {
                // 自己、地面等都不管
                continue;
            }
            if (Mathf.Abs(dummy.Depth - depthActor.Depth) > zReach)
            {
                // 深度差太远，从前后排之间飞过去
                continue;
            }
            dummy.TakeDamage(damage);
            Destroy(gameObject);
            return;
        }
    }
}
