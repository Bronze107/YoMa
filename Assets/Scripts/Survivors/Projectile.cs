using System;
using UnityEngine;

// 子弹：朝 direction（单位向量，由 AutoWeapon 赋值）匀速直飞，碰到敌人扣血。
// speed <= 0 不自走、lifeTime <= 0 不自毁——环绕弹正靠这两项关掉自我驱动，
// 位置每帧由 AutoWeapon 摆，destroyOnHit = false 保证转圈蹭敌不会撞一下就没
public class Projectile : MonoBehaviour
{
    [Header("运行时由 AutoWeapon 赋值")]
    public Vector2 direction;
    public float speed;
    public float damage;
    public float lifeTime;
    public bool destroyOnHit = true;

    void Start()
    {
        Collider2D ownCollider = GetComponent<Collider2D>();
        if (ownCollider == null || !ownCollider.isTrigger)
        {
            throw new InvalidOperationException(
                "Projectile: " + name + " 需要触发器碰撞体（Collider2D 的 Is Trigger 勾上），命中检测走触发器");
        }
    }

    void Update()
    {
        if (speed > 0f)
        {
            transform.position += (Vector3)(direction * speed * Time.deltaTime);
        }
        if (lifeTime > 0f)
        {
            lifeTime -= Time.deltaTime;
            if (lifeTime <= 0f)
            {
                Destroy(gameObject);
            }
        }
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        // 只认敌人：场上宝石、玩家也都是触发器，会扫过子弹
        Enemy enemy = other.GetComponent<Enemy>();
        if (enemy == null)
        {
            return;
        }
        enemy.TakeDamage(damage);
        if (destroyOnHit)
        {
            Destroy(gameObject);
        }
    }
}
