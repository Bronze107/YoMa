using System;
using UnityEngine;

// 弹丸：沿水平方向匀速直飞、深度固定不变，撞到深度差在 zReach 内的木桩就掉血、
// 随即自毁。命中走手动重叠检测而不是触发器回调：深度过滤是命中判定的一部分，
// 自己做一眼能看完。代价是预制体的碰撞体只当命中框的尺寸探针，必须勾 Is Trigger，
// 否则它会被玩家刚体当成墙撞上
public class BrawlerProjectile : MonoBehaviour
{
    [Header("运行时由 Weapon 赋值")]
    public int direction = 1;
    public float speed;
    public float damage;
    public float lifeTime;
    public float depth;
    public float zReach;
    public LayerMask hitMask = ~0;

    Collider2D ownCollider;

    void Start()
    {
        ownCollider = GetComponent<Collider2D>();
        if (ownCollider == null || !ownCollider.isTrigger)
        {
            throw new InvalidOperationException(
                "BrawlerProjectile: " + name + " 需要触发器碰撞体（Collider2D 的 Is Trigger 勾上），"
                + "它只当命中框的尺寸探针；不勾会被玩家刚体当成墙撞上");
        }
        SpriteRenderer spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null)
        {
            throw new InvalidOperationException(
                "BrawlerProjectile: " + name + " 缺少 SpriteRenderer，弹体不可见，请先 Add Component -> Sprite Renderer");
        }
        if (direction == 0 || speed <= 0f || damage <= 0f || lifeTime <= 0f || zReach < 0f)
        {
            throw new InvalidOperationException(
                "BrawlerProjectile: " + name + " 运行时赋值非法：direction 不能为 0，"
                + "speed/damage/lifeTime 必须 > 0，zReach 必须 >= 0（当前 " + direction + " / " + speed
                + " / " + damage + " / " + lifeTime + " / " + zReach + "）");
        }
        // 出生按自己的深度定一次遮挡顺序，之后不再动（深度固定）
        spriteRenderer.sortingOrder = -Mathf.RoundToInt(depth * 100f);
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
            if (Mathf.Abs(dummy.Depth - depth) > zReach)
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
