using System;
using UnityEngine;

// 手动武器：玩家按攻击键且冷却好时出手一次。同一脚本两种类型：
// Melee 在身前摆一个瞬时命中框，Ranged 发射弹丸。命中都按深度差过滤
// （|目标 z - 攻击者 z| <= zReach 才算打到），沿用 AutoWeapon 一脚本多模式的做法。
// 加武器类型 = 加枚举 + 加一段出手逻辑
public class Weapon : MonoBehaviour
{
    public enum WeaponKind
    {
        Melee,
        Ranged
    }

    public WeaponKind kind;

    [Header("共用")]
    public float damage = 10f;
    // 两次出手的最小间隔
    public float attackInterval = 0.5f;
    // 深度判定容差：与目标 z 差超过它的打不到
    public float zReach = 0.6f;
    public LayerMask hitMask = ~0;

    [Header("Melee 专用")]
    // 命中框中心离玩家的距离和尺寸
    public float hitDistance = 1f;
    public float hitWidth = 1.2f;
    public float hitHeight = 1f;

    [Header("Ranged 专用")]
    public BrawlerProjectile projectilePrefab;
    public float projectileSpeed = 10f;
    public float projectileLifeTime = 2f;

    float cooldownLeft;

    void Awake()
    {
        // 校验分共用 + 按类型两段：合成一段会强迫 Melee 填弹速，全是用不上的字段
        if (damage <= 0f || attackInterval <= 0f || zReach < 0f)
        {
            throw new InvalidOperationException(
                "Weapon: " + name + " (" + kind + ") 的 damage/attackInterval 必须 > 0，zReach 必须 >= 0（当前 "
                + damage + " / " + attackInterval + " / " + zReach + "）");
        }
        if (kind == WeaponKind.Melee)
        {
            if (hitWidth <= 0f || hitHeight <= 0f)
            {
                throw new InvalidOperationException(
                    "Weapon: " + name + " (Melee) 的 hitWidth/hitHeight 必须 > 0（当前 " + hitWidth + " / " + hitHeight + "）");
            }
        }
        else if (projectilePrefab == null || projectileSpeed <= 0f || projectileLifeTime <= 0f)
        {
            throw new InvalidOperationException(
                "Weapon: " + name + " (Ranged) 需要 projectilePrefab，且 projectileSpeed/projectileLifeTime 必须 > 0（当前 "
                + projectileSpeed + " / " + projectileLifeTime + "）");
        }
    }

    void Update()
    {
        if (cooldownLeft > 0f)
        {
            cooldownLeft -= Time.deltaTime;
        }
    }

    // 攻击者信息全走参数，武器不反向伸手进玩家组件。返回是否真的出手（冷却中不动）
    public bool TryAttack(Vector2 origin, int facing, float attackerDepth)
    {
        if (cooldownLeft > 0f)
        {
            return false;
        }
        cooldownLeft = attackInterval;
        if (kind == WeaponKind.Melee)
        {
            MeleeAttack(origin, facing, attackerDepth);
        }
        else
        {
            RangedAttack(origin, facing, attackerDepth);
        }
        return true;
    }

    void MeleeAttack(Vector2 origin, int facing, float attackerDepth)
    {
        Vector2 center = origin + new Vector2(facing * hitDistance, 0f);
        Collider2D[] hits = Physics2D.OverlapBoxAll(center, new Vector2(hitWidth, hitHeight), 0f, hitMask);
        foreach (Collider2D hit in hits)
        {
            // 原型只有木桩一种可打目标；玩家自己、地面都命中不了。出现第二种可打目标时再抽公共接口
            BrawlerDummy dummy = hit.GetComponentInParent<BrawlerDummy>();
            if (dummy == null)
            {
                continue;
            }
            if (Mathf.Abs(dummy.Depth - attackerDepth) > zReach)
            {
                continue;
            }
            dummy.TakeDamage(damage);
        }
    }

    void RangedAttack(Vector2 origin, int facing, float attackerDepth)
    {
        Vector2 spawnPosition = origin + new Vector2(facing * 0.5f, 0f);
        BrawlerProjectile projectile = Instantiate(projectilePrefab, spawnPosition, Quaternion.identity);
        // 运行时赋值（参照 Survivors：弹药是资产，代码拿不到，参数由武器给）
        projectile.direction = facing;
        projectile.speed = projectileSpeed;
        projectile.damage = damage;
        projectile.lifeTime = projectileLifeTime;
        projectile.zReach = zReach;
        projectile.hitMask = hitMask;
        // 深度进 DepthActor：视觉抬高、排序、命中判定都从它读，弹丸自己不留第二份
        projectile.GetComponent<DepthActor>().SetDepth(attackerDepth);
    }
}
