using System;
using System.Collections.Generic;
using UnityEngine;

// 自动武器。同一脚本四种模式，靠 kind 区分，玩家身上想挂几把挂几把：
// AimedShot 定时向最近敌人齐射子弹，Sword 在身前挥出一片短命命中体（一次打一片），
// Spear 向目标方向刺出穿透的长命中体，Orbit 让一圈弹绕着玩家转、蹭到就掉血。
// 前三种方向性武器都自动索敌最近敌人，扇形参数 shotCount/spreadAngle 共用；
// 每种模式只用自己那组参数。武器不手动挂到玩家上：由 SurvivorPlayer 的武器池
// 代码生成（CreateWeapon），spawner/player 引用在 Awake 里自动查找
public class AutoWeapon : MonoBehaviour
{
    public enum WeaponKind
    {
        AimedShot,
        Orbit,
        Sword,
        Spear
    }

    public WeaponKind kind;

    [Header("共用")]
    public Projectile projectilePrefab;
    public float damage = 10f;

    [Header("方向性武器共用（AimedShot/Sword/Spear）")]
    public int shotCount = 1;
    // 相邻两发的夹角；shotCount = 1 时不起作用
    public float spreadAngle = 10f;

    [Header("AimedShot 专用")]
    public float fireInterval = 1.2f;
    public float projectileSpeed = 8f;
    public float projectileLifeTime = 2.5f;

    [Header("Sword 专用")]
    public float swingInterval = 1f;
    // 命中体中心离玩家的距离；0 = 覆盖玩家自身位置
    public float swingRange = 1f;
    // 命中体尺寸。直接覆写实例的 localScale，不吃 prefab 自身缩放：
    // Inspector 里填多大，场上命中体就多大
    public float swingWidth = 1.6f;
    public float swingHeight = 1f;
    // 命中体存活秒数：期间进出命中体的敌人都会被打到
    public float swingDuration = 0.2f;

    [Header("Spear 专用")]
    public float thrustInterval = 1.4f;
    public float thrustSpeed = 10f;
    public float thrustLength = 2.5f;
    public float thrustWidth = 0.6f;
    // 存活秒数；刺出距离 = thrustSpeed × thrustDuration
    public float thrustDuration = 0.3f;

    [Header("Orbit 专用")]
    public int orbCount = 3;
    public float orbitRadius = 1.5f;
    // 弧度/秒
    public float orbitAngularSpeed = 2f;

    // 引用自动查找：场景里刷怪器和玩家各只有一个，省去逐个武器拖引用
    EnemySpawner spawner;
    SurvivorPlayer player;
    // 出手冷却，非 Orbit 模式共用（一把武器只有一种模式，不冲突）
    float cooldownLeft;
    float orbitAngle;
    // 环绕弹由本组件摆位置、独占管理；被销毁的条目在 LayoutOrbs 里清
    List<Projectile> orbs = new List<Projectile>();

    void Awake()
    {
        spawner = FindObjectOfType<EnemySpawner>();
        player = FindObjectOfType<SurvivorPlayer>();

        // 校验分"共用 + 按模式"两段：合成一段会强迫 Sword 去填弹速、
        // 强迫 Orbit 去填 spawner，全是用不上的字段
        if (projectilePrefab == null || damage <= 0f)
        {
            throw new InvalidOperationException(
                "AutoWeapon: " + name + " 需要 projectilePrefab，且 damage > 0（当前 " + damage + "）");
        }
        if (kind == WeaponKind.Orbit)
        {
            if (player == null)
            {
                throw new InvalidOperationException(
                    "AutoWeapon: " + name + " (Orbit) 自动查找 SurvivorPlayer 失败，场景里必须有一个（环绕中心）");
            }
            if (orbCount < 1 || orbitRadius <= 0f || orbitAngularSpeed <= 0f)
            {
                throw new InvalidOperationException(
                    "AutoWeapon: " + name + " (Orbit) 的 orbCount >= 1、orbitRadius/orbitAngularSpeed 必须 > 0");
            }
            return;
        }

        // 三种方向性武器共用索敌和扇形参数
        if (spawner == null)
        {
            throw new InvalidOperationException(
                "AutoWeapon: " + name + " (" + kind + ") 自动查找 EnemySpawner 失败，"
                + "场景里必须有一个（找最近敌人用）");
        }
        if (shotCount < 1)
        {
            throw new InvalidOperationException(
                "AutoWeapon: " + name + " (" + kind + ") 的 shotCount 必须 >= 1（当前 " + shotCount + "）");
        }
        if (kind == WeaponKind.AimedShot)
        {
            if (fireInterval <= 0f || projectileSpeed <= 0f || projectileLifeTime <= 0f)
            {
                throw new InvalidOperationException(
                    "AutoWeapon: " + name + " (AimedShot) 的 fireInterval/projectileSpeed/projectileLifeTime 必须 > 0");
            }
        }
        else if (kind == WeaponKind.Sword)
        {
            if (swingInterval <= 0f || swingRange < 0f
                || swingWidth <= 0f || swingHeight <= 0f || swingDuration <= 0f)
            {
                throw new InvalidOperationException(
                    "AutoWeapon: " + name + " (Sword) 的 swingInterval/swingWidth/swingHeight/swingDuration 必须 > 0、"
                    + "swingRange 必须 >= 0（当前 " + swingRange + "）");
            }
        }
        else
        {
            if (thrustInterval <= 0f || thrustSpeed <= 0f
                || thrustLength <= 0f || thrustWidth <= 0f || thrustDuration <= 0f)
            {
                throw new InvalidOperationException(
                    "AutoWeapon: " + name + " (Spear) 的 thrustInterval/thrustSpeed/thrustLength/thrustWidth/thrustDuration 必须 > 0");
            }
        }
    }

    void Start()
    {
        if (kind == WeaponKind.Orbit)
        {
            for (int i = 0; i < orbCount; i++)
            {
                SpawnOrb();
            }
            LayoutOrbs();
        }
    }

    void Update()
    {
        if (kind == WeaponKind.Orbit)
        {
            UpdateOrbit();
            return;
        }

        cooldownLeft -= Time.deltaTime;
        if (cooldownLeft > 0f)
        {
            return;
        }
        Enemy target = spawner.FindNearestEnemy(transform.position);
        if (target == null)
        {
            // 没目标不消耗冷却：敌人一进视野立刻出手，不用再空等一轮
            return;
        }
        Vector2 baseDirection = ((Vector2)target.transform.position - (Vector2)transform.position).normalized;
        if (kind == WeaponKind.AimedShot)
        {
            FireVolley(baseDirection);
            cooldownLeft = fireInterval;
        }
        else if (kind == WeaponKind.Sword)
        {
            SwingVolley(baseDirection);
            cooldownLeft = swingInterval;
        }
        else
        {
            ThrustVolley(baseDirection);
            cooldownLeft = thrustInterval;
        }
    }

    // 扇形第 i 发的出手方向：以 baseDirection 为中心对称摊开，相邻两发差 spreadAngle
    Vector2 FanDirection(Vector2 baseDirection, int index)
    {
        float angleOffset = (index - (shotCount - 1) * 0.5f) * spreadAngle;
        return Rotate(baseDirection, angleOffset * Mathf.Deg2Rad);
    }

    void FireVolley(Vector2 baseDirection)
    {
        for (int i = 0; i < shotCount; i++)
        {
            Projectile projectile = Instantiate(projectilePrefab, transform.position, Quaternion.identity);
            projectile.direction = FanDirection(baseDirection, i);
            projectile.speed = projectileSpeed;
            projectile.damage = damage;
            projectile.lifeTime = projectileLifeTime;
        }
    }

    void SwingVolley(Vector2 baseDirection)
    {
        for (int i = 0; i < shotCount; i++)
        {
            Vector2 direction = FanDirection(baseDirection, i);
            Projectile slash = Instantiate(projectilePrefab,
                (Vector2)transform.position + direction * swingRange,
                Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg));
            slash.transform.localScale = new Vector3(swingWidth, swingHeight, 1f);
            slash.direction = direction;
            // 命中体不自走：挥砍停在原地，靠 swingDuration 的短命窗口打进出的敌人
            slash.speed = 0f;
            slash.damage = damage;
            slash.lifeTime = swingDuration;
            // 不自毁：一次挥砍要打到命中体内的所有敌人，不能被第一个撞没
            slash.destroyOnHit = false;
        }
    }

    void ThrustVolley(Vector2 baseDirection)
    {
        for (int i = 0; i < shotCount; i++)
        {
            Vector2 direction = FanDirection(baseDirection, i);
            // 从身前半个杆长刺出：起点尾端刚好贴着自己，矛身整体在身前
            Projectile thrust = Instantiate(projectilePrefab,
                (Vector2)transform.position + direction * (thrustLength * 0.5f),
                Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg));
            thrust.transform.localScale = new Vector3(thrustLength, thrustWidth, 1f);
            thrust.direction = direction;
            thrust.speed = thrustSpeed;
            thrust.damage = damage;
            thrust.lifeTime = thrustDuration;
            // 穿刺：沿途敌人逐个判定，不被第一个挡住
            thrust.destroyOnHit = false;
        }
    }

    void UpdateOrbit()
    {
        // 转角放在 Update 而不是 FixedUpdate：弹是纯 Transform 摆位，
        // 和相机同帧刷新更顺，碰撞精度对原型足够
        orbitAngle += orbitAngularSpeed * Time.deltaTime;
        LayoutOrbs();
    }

    void LayoutOrbs()
    {
        for (int i = orbs.Count - 1; i >= 0; i--)
        {
            if (orbs[i] == null)
            {
                orbs.RemoveAt(i);
            }
        }
        // 数量变化（多重弹升级）后整圈重新均分，不留空档
        for (int i = 0; i < orbs.Count; i++)
        {
            float angle = orbitAngle + i * (Mathf.PI * 2f / orbs.Count);
            Vector3 offset = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * orbitRadius;
            orbs[i].transform.position = player.transform.position + offset;
        }
    }

    void SpawnOrb()
    {
        Projectile orb = Instantiate(projectilePrefab, player.transform.position, Quaternion.identity);
        // 环绕弹不自走、不自毁，位置每帧由 LayoutOrbs 摆。destroyOnHit = false：
        // 蹭一下不能把弹撞没，每转一圈对同一敌人重新判定一次进出，就是它的输出节奏
        orb.speed = 0f;
        orb.lifeTime = 0f;
        orb.destroyOnHit = false;
        orb.damage = damage;
        orbs.Add(orb);
    }

    // 伤害乘数。环绕弹已经在场，damage 字段要跟着刷，否则升级只对新生成的弹生效
    public void MultiplyDamage(float factor)
    {
        damage *= factor;
        for (int i = 0; i < orbs.Count; i++)
        {
            if (orbs[i] != null)
            {
                orbs[i].damage = damage;
            }
        }
    }

    // 射速乘数，四种模式的"快"含义各不相同：AimedShot/Sword/Spear 是出手间隔
    // 除以 factor，Orbit 是角速度乘 factor（转得快 = 蹭得频）
    public void MultiplyRate(float factor)
    {
        if (kind == WeaponKind.Orbit)
        {
            orbitAngularSpeed *= factor;
        }
        else if (kind == WeaponKind.Sword)
        {
            swingInterval /= factor;
        }
        else if (kind == WeaponKind.Spear)
        {
            thrustInterval /= factor;
        }
        else
        {
            fireInterval /= factor;
        }
    }

    // +1 发弹：Orbit 多一颗环绕弹，其余三种是扇形多摊一份
    public void AddProjectile()
    {
        if (kind == WeaponKind.Orbit)
        {
            orbCount++;
            SpawnOrb();
        }
        else
        {
            shotCount++;
        }
    }

    static Vector2 Rotate(Vector2 vector, float radians)
    {
        float cos = Mathf.Cos(radians);
        float sin = Mathf.Sin(radians);
        return new Vector2(vector.x * cos - vector.y * sin, vector.x * sin + vector.y * cos);
    }
}
