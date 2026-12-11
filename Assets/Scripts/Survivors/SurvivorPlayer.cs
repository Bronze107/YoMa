using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// 幸存者玩法的玩家：八向移动、经验升级、受击无敌帧、死亡结算。
// 重力和旋转在 Awake 里直接锁掉，Inspector 不用再手动配刚体这两项
[RequireComponent(typeof(Rigidbody2D))]
public class SurvivorPlayer : MonoBehaviour
{
    [Header("移动")]
    public float moveSpeed = 5f;

    [Header("生存")]
    public float maxHealth = 100f;
    // 受击后的无敌秒数。没有它，单只敌人的伤害节流会被多只敌人叠成
    // "每帧都在掉血"——节流是按敌人算的，无敌帧才是在玩家这边的总闸
    public float invulnerableTime = 0.5f;

    [Header("拾取")]
    public float pickupRadius = 2f;

    [Header("武器（升级对这里的每一把生效）")]
    public AutoWeapon[] weapons;

    [Header("运行时状态（只读，方便调试看数）")]
    public float health;
    public int level = 1;
    public float xp;
    public float xpToNext;
    public int killCount;
    public bool dead;
    // 非 null 表示正在等三选一，界面由 SurvivorHud 读它绘制
    public UpgradeOption[] pendingUpgrades;

    Rigidbody2D rb;
    Vector2 moveInput;
    float invulnerableLeft;
    int pendingLevelUps;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        // 站着不动 0.5 秒刚体会入睡，睡着的刚体可能收不到敌人触发器的 Stay 回调，
        // 表现为贴身站着却偶尔不掉血
        rb.sleepMode = RigidbodySleepMode2D.NeverSleep;

        if (moveSpeed <= 0f || maxHealth <= 0f || invulnerableTime < 0f || pickupRadius <= 0f)
        {
            throw new InvalidOperationException(
                "SurvivorPlayer: " + name + " 参数非法：moveSpeed/maxHealth/pickupRadius 必须 > 0（当前 "
                + moveSpeed + " / " + maxHealth + " / " + pickupRadius + "），invulnerableTime 必须 >= 0（当前 "
                + invulnerableTime + "）");
        }
        if (weapons == null || weapons.Length == 0)
        {
            throw new InvalidOperationException(
                "SurvivorPlayer: " + name + " 的 weapons 至少要拖一把 AutoWeapon 进来，升级选项要按这里的武器生效");
        }
        for (int i = 0; i < weapons.Length; i++)
        {
            if (weapons[i] == null)
            {
                throw new InvalidOperationException(
                    "SurvivorPlayer: weapons[" + i + "] 是空的，请补齐或缩短数组");
            }
        }

        health = maxHealth;
        xpToNext = XpForLevel(level);
    }

    void Update()
    {
        if (dead)
        {
            // 重开键在这里读：timescale 冻在 0 不影响 Update 和输入
            if (Input.GetKeyDown(KeyCode.R))
            {
                Restart();
            }
            return;
        }

        moveInput = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        // 斜向归一化，否则斜着走快 √2 倍
        if (moveInput.sqrMagnitude > 1f)
        {
            moveInput.Normalize();
        }

        if (invulnerableLeft > 0f)
        {
            invulnerableLeft -= Time.deltaTime;
        }

        // 一次只开一轮三选一；连升多级的排队，选完一轮再开下一轮
        if (pendingLevelUps > 0 && pendingUpgrades == null)
        {
            pendingUpgrades = BuildUpgradeChoices();
            Time.timeScale = 0f;
        }
    }

    void FixedUpdate()
    {
        rb.velocity = moveInput * moveSpeed;
    }

    public void TakeDamage(float amount)
    {
        if (dead || invulnerableLeft > 0f)
        {
            return;
        }
        health -= amount;
        invulnerableLeft = invulnerableTime;
        if (health <= 0f)
        {
            health = 0f;
            dead = true;
            moveInput = Vector2.zero;
            rb.velocity = Vector2.zero;
            // 冻结全局时钟当作"游戏结束"状态机：场上刷怪、敌人、子弹一起停住
            Time.timeScale = 0f;
        }
    }

    public void GainXp(int amount)
    {
        xp += amount;
        while (xp >= xpToNext)
        {
            xp -= xpToNext;
            level++;
            pendingLevelUps++;
            xpToNext = XpForLevel(level);
        }
    }

    public void RegisterKill()
    {
        killCount++;
    }

    public void ChooseUpgrade(int index)
    {
        if (pendingUpgrades == null || index < 0 || index >= pendingUpgrades.Length)
        {
            throw new InvalidOperationException(
                "SurvivorPlayer: ChooseUpgrade 下标 " + index + " 非法，当前待选 "
                + ((pendingUpgrades == null) ? 0 : pendingUpgrades.Length) + " 项");
        }
        pendingUpgrades[index].apply();
        pendingLevelUps--;
        pendingUpgrades = (pendingLevelUps > 0) ? BuildUpgradeChoices() : null;
        if (pendingUpgrades == null)
        {
            Time.timeScale = 1f;
        }
    }

    // 经验曲线：5 点起步、每级 +3。原型阶段不用指数曲线，几分钟内能稳定见到升级节奏
    static int XpForLevel(int level)
    {
        return 5 + 3 * level;
    }

    // 从升级池无放回抽 3 个不重复的选项
    UpgradeOption[] BuildUpgradeChoices()
    {
        List<UpgradeOption> pool = BuildUpgradePool();
        UpgradeOption[] picks = new UpgradeOption[3];
        for (int i = 0; i < picks.Length; i++)
        {
            int j = UnityEngine.Random.Range(i, pool.Count);
            UpgradeOption swap = pool[i];
            pool[i] = pool[j];
            pool[j] = swap;
            picks[i] = pool[i];
        }
        return picks;
    }

    // 升级效果集中在这一处写死：改数值就改对应 apply 那一行
    List<UpgradeOption> BuildUpgradePool()
    {
        List<UpgradeOption> pool = new List<UpgradeOption>
        {
            new UpgradeOption { title = "疾风之靴", description = "移动速度 +15%",
                apply = () => moveSpeed *= 1.15f },
            new UpgradeOption { title = "生命强化", description = "最大生命 +25，并回满",
                apply = () => { maxHealth += 25f; health = maxHealth; } },
            new UpgradeOption { title = "磁石", description = "拾取半径 +35%",
                apply = () => pickupRadius *= 1.35f },
            new UpgradeOption { title = "磨刀石", description = "全部武器伤害 +25%",
                apply = () => { for (int i = 0; i < weapons.Length; i++) weapons[i].MultiplyDamage(1.25f); } },
            new UpgradeOption { title = "急速", description = "出手间隔 -13%（环绕武器为转速 +15%）",
                apply = () => { for (int i = 0; i < weapons.Length; i++) weapons[i].MultiplyRate(1.15f); } },
            new UpgradeOption { title = "多重弹", description = "每把武器 +1 发弹（扇形展开 / 环绕多一颗）",
                apply = () => { for (int i = 0; i < weapons.Length; i++) weapons[i].AddProjectile(); } }
        };
        return pool;
    }

    void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
}
