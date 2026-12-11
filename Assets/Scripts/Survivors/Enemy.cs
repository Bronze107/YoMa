using System;
using UnityEngine;

// 敌人：朝玩家平移，贴身按 damageInterval 节流扣血，死亡掉经验宝石。
// 必须挂 Dynamic 的 Rigidbody2D（脚本只锁重力和旋转）——触发器回调靠它。
// player 引用由 EnemySpawner 出怪时塞进来，gemPrefab 在 prefab 上配
[RequireComponent(typeof(Rigidbody2D))]
public class Enemy : MonoBehaviour
{
    [Header("属性")]
    public float maxHealth = 30f;
    public float moveSpeed = 2f;
    public float contactDamage = 10f;
    // OnTriggerStay2D 每个物理帧都回调，伤害必须按这个间隔节流，
    // 否则贴住玩家是"每秒 50 次伤害"而不是"每 0.5 秒一次"
    public float damageInterval = 0.5f;
    public int xpValue = 1;

    [Header("掉落")]
    // 在 prefab 上指定宝石 prefab；掉落时把敌人身上的 xpValue 传给宝石
    public XpGem gemPrefab;

    [Header("受击闪色")]
    public float flashDuration = 0.1f;

    // 出怪时由 EnemySpawner 指定，Awake 时还不存在，所以是隐藏字段
    [HideInInspector] public SurvivorPlayer player;

    Rigidbody2D rb;
    SpriteRenderer spriteRenderer;
    float health;
    float hitCooldownLeft;
    float flashTimeLeft;
    Color baseColor;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        rb.sleepMode = RigidbodySleepMode2D.NeverSleep;

        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null)
        {
            throw new InvalidOperationException(
                "Enemy: " + name + " 缺少 SpriteRenderer（受击闪色用），请 Add Component > Sprite Renderer");
        }
        Collider2D ownCollider = GetComponent<Collider2D>();
        if (ownCollider == null || !ownCollider.isTrigger)
        {
            throw new InvalidOperationException(
                "Enemy: " + name + " 需要触发器碰撞体（Collider2D 的 Is Trigger 勾上）："
                + "贴身伤害和子弹命中都走触发器，实心碰撞体只会把玩家撞飞");
        }
        if (maxHealth <= 0f || moveSpeed <= 0f || contactDamage <= 0f
            || damageInterval <= 0f || xpValue < 1 || flashDuration < 0f)
        {
            throw new InvalidOperationException(
                "Enemy: " + name + " 参数非法：maxHealth/moveSpeed/contactDamage/damageInterval 必须 > 0（当前 "
                + maxHealth + " / " + moveSpeed + " / " + contactDamage + " / " + damageInterval
                + "），xpValue >= 1（当前 " + xpValue + "），flashDuration >= 0（当前 " + flashDuration + "）");
        }

        health = maxHealth;
        baseColor = spriteRenderer.color;
    }

    void Start()
    {
        // player 由实例化方在 Awake 之后、Start 之前配置好；缺任一项都跑不起来，直接报错
        if (player == null)
        {
            throw new InvalidOperationException(
                "Enemy: " + name + " 缺少 player 引用，敌人只能由 EnemySpawner 生成");
        }
        if (gemPrefab == null)
        {
            throw new InvalidOperationException(
                "Enemy: " + name + " 缺少 gemPrefab，请在 prefab 的 Enemy 组件上拖入宝石 prefab");
        }
    }

    void Update()
    {
        if (hitCooldownLeft > 0f)
        {
            hitCooldownLeft -= Time.deltaTime;
        }
        if (flashTimeLeft > 0f)
        {
            flashTimeLeft -= Time.deltaTime;
        }
        spriteRenderer.color = (flashTimeLeft > 0f) ? Color.red : baseColor;
    }

    void FixedUpdate()
    {
        // 玩家死亡时全局时钟已冻结，这里是兜底：万一时钟恢复而人没了，原地站住
        if (player == null || player.dead)
        {
            rb.velocity = Vector2.zero;
            return;
        }
        Vector2 direction = ((Vector2)player.transform.position - rb.position).normalized;
        rb.velocity = direction * moveSpeed;
    }

    void OnTriggerStay2D(Collider2D other)
    {
        if (other.GetComponent<SurvivorPlayer>() == null || hitCooldownLeft > 0f)
        {
            return;
        }
        player.TakeDamage(contactDamage);
        hitCooldownLeft = damageInterval;
    }

    public void TakeDamage(float amount)
    {
        // 已经死了就不再受理：同一帧多发子弹命中时，第二发不该再掉一颗宝石
        if (health <= 0f)
        {
            return;
        }
        health -= amount;
        flashTimeLeft = flashDuration;
        if (health <= 0f)
        {
            Die();
        }
    }

    void Die()
    {
        XpGem gem = Instantiate(gemPrefab, transform.position, Quaternion.identity);
        gem.player = player;
        gem.xpValue = xpValue;
        player.RegisterKill();
        Destroy(gameObject);
    }
}
