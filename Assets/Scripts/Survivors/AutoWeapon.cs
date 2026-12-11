using System;
using System.Collections.Generic;
using UnityEngine;

// 自动武器。同一脚本两种模式，靠 kind 区分；玩家身上挂两把就是初始配装：
// AimedShot 定时向最近敌人齐射，Orbit 让一圈弹绕着玩家转、蹭到就掉血。
// 每种模式只用自己那组参数，Inspector 上没标当前模式的参数留空即可
public class AutoWeapon : MonoBehaviour
{
    public enum WeaponKind
    {
        AimedShot,
        Orbit
    }

    public WeaponKind kind;

    [Header("共用")]
    public Projectile projectilePrefab;
    public float damage = 10f;

    [Header("AimedShot 专用")]
    // 找目标用；Orbit 不需要
    public EnemySpawner spawner;
    public float fireInterval = 1.2f;
    public float projectileSpeed = 8f;
    public float projectileLifeTime = 2.5f;
    public int shotCount = 1;
    // 齐射相邻两发的夹角；shotCount = 1 时不起作用
    public float spreadAngle = 10f;

    [Header("Orbit 专用")]
    public SurvivorPlayer player;
    public int orbCount = 3;
    public float orbitRadius = 1.5f;
    // 弧度/秒
    public float orbitAngularSpeed = 2f;

    float fireCooldown;
    float orbitAngle;
    // 环绕弹由本组件摆位置、独占管理；被销毁的条目在 LayoutOrbs 里清
    List<Projectile> orbs = new List<Projectile>();

    void Awake()
    {
        // 校验分"共用 + 按模式"两段：合成一段会强迫 Orbit 去填 spawner、
        // 强迫 AimedShot 去填环绕参数，全是用不上的字段
        if (projectilePrefab == null || damage <= 0f)
        {
            throw new InvalidOperationException(
                "AutoWeapon: " + name + " 需要 projectilePrefab，且 damage > 0（当前 " + damage + "）");
        }
        if (kind == WeaponKind.AimedShot)
        {
            if (spawner == null || fireInterval <= 0f || projectileSpeed <= 0f
                || projectileLifeTime <= 0f || shotCount < 1)
            {
                throw new InvalidOperationException(
                    "AutoWeapon: " + name + " (AimedShot) 需要 spawner 引用，"
                    + "fireInterval/projectileSpeed/projectileLifeTime 必须 > 0、shotCount >= 1");
            }
        }
        else
        {
            if (player == null || orbCount < 1 || orbitRadius <= 0f || orbitAngularSpeed <= 0f)
            {
                throw new InvalidOperationException(
                    "AutoWeapon: " + name + " (Orbit) 需要 player 引用，"
                    + "orbCount >= 1、orbitRadius/orbitAngularSpeed 必须 > 0");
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
        if (kind == WeaponKind.AimedShot)
        {
            UpdateAimedShot();
        }
        else
        {
            UpdateOrbit();
        }
    }

    void UpdateAimedShot()
    {
        fireCooldown -= Time.deltaTime;
        if (fireCooldown > 0f)
        {
            return;
        }
        Enemy target = spawner.FindNearestEnemy(transform.position);
        if (target == null)
        {
            // 没目标不消耗冷却：敌人一进视野立刻开火，不用再空等一轮
            return;
        }
        fireCooldown = fireInterval;
        Vector2 baseDirection = ((Vector2)target.transform.position - (Vector2)transform.position).normalized;
        for (int i = 0; i < shotCount; i++)
        {
            // 扇形以瞄准方向为中心对称摊开，相邻两发差 spreadAngle
            float angleOffset = (i - (shotCount - 1) * 0.5f) * spreadAngle;
            Projectile projectile = Instantiate(projectilePrefab, transform.position, Quaternion.identity);
            projectile.direction = Rotate(baseDirection, angleOffset * Mathf.Deg2Rad);
            projectile.speed = projectileSpeed;
            projectile.damage = damage;
            projectile.lifeTime = projectileLifeTime;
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

    // 射速乘数。两种模式的"快"含义不同：AimedShot 是开火间隔除以 factor，
    // Orbit 是角速度乘 factor（转得快 = 蹭得频）
    public void MultiplyRate(float factor)
    {
        if (kind == WeaponKind.AimedShot)
        {
            fireInterval /= factor;
        }
        else
        {
            orbitAngularSpeed *= factor;
        }
    }

    // +1 发弹：AimedShot 每次齐射多一发（扇形自动摊开），Orbit 多一颗环绕弹
    public void AddProjectile()
    {
        if (kind == WeaponKind.AimedShot)
        {
            shotCount++;
        }
        else
        {
            orbCount++;
            SpawnOrb();
        }
    }

    static Vector2 Rotate(Vector2 vector, float radians)
    {
        float cos = Mathf.Cos(radians);
        float sin = Mathf.Sin(radians);
        return new Vector2(vector.x * cos - vector.y * sin, vector.x * sin + vector.y * cos);
    }
}
