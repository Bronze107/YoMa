using System;
using UnityEngine;

// 经验宝石：进入玩家拾取半径后被吸向玩家，碰到就加经验。
// 不挂刚体——触发器回调靠玩家的刚体，宝石自己每帧挪 Transform 就够。
// player 引用由敌人死亡掉落时指定
public class XpGem : MonoBehaviour
{
    [Header("属性")]
    public int xpValue = 1;
    // 被吸向玩家的速度，要比玩家跑速快才追得上
    public float magnetSpeed = 8f;

    [HideInInspector] public SurvivorPlayer player;

    void Start()
    {
        if (player == null)
        {
            throw new InvalidOperationException(
                "XpGem: " + name + " 缺少 player 引用，宝石只能由 Enemy 死亡掉落生成");
        }
        Collider2D ownCollider = GetComponent<Collider2D>();
        if (ownCollider == null || !ownCollider.isTrigger)
        {
            throw new InvalidOperationException(
                "XpGem: " + name + " 需要触发器碰撞体（Collider2D 的 Is Trigger 勾上）");
        }
        if (xpValue < 1 || magnetSpeed <= 0f)
        {
            throw new InvalidOperationException(
                "XpGem: " + name + " 需要 xpValue >= 1（当前 " + xpValue + "）、magnetSpeed > 0（当前 " + magnetSpeed + "）");
        }
    }

    void Update()
    {
        Vector3 toPlayer = player.transform.position - transform.position;
        float pickupRadius = player.pickupRadius;
        if (toPlayer.sqrMagnitude <= pickupRadius * pickupRadius)
        {
            transform.position = Vector3.MoveTowards(
                transform.position, player.transform.position, magnetSpeed * Time.deltaTime);
        }
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        // 敌人也是触发器、会扫过宝石，只认玩家
        if (other.GetComponent<SurvivorPlayer>() == null)
        {
            return;
        }
        player.GainXp(xpValue);
        Destroy(gameObject);
    }
}
