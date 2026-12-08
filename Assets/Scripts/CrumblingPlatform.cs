using System;
using UnityEngine;

// 被玩家从顶面踩上后抖动警告，然后消失，过一段时间重生。
// prefab 结构：SpriteRenderer + BoxCollider2D，碰撞体放在根节点。
public class CrumblingPlatform : MonoBehaviour
{
    [Header("踩上后抖动警告的秒数")]
    public float shakeDuration = 0.5f;
    [Header("消失后到重生的秒数")]
    public float respawnDelay = 3f;
    [Header("警告期的颜色")]
    public Color warningColor = Color.red;

    enum State { Idle, Shaking, Gone }

    Collider2D ownCollider;
    SpriteRenderer spriteRenderer;
    Color originalColor;
    Vector3 homePosition;
    Vector2 homeColliderSize;
    Vector2 homeColliderOffset;
    ContactFilter2D respawnFilter;
    readonly Collider2D[] overlapBuffer = new Collider2D[1];
    State state = State.Idle;
    float stateTimeLeft;

    void Awake()
    {
        ownCollider = GetComponent<Collider2D>();
        if (ownCollider == null)
        {
            throw new InvalidOperationException(
                "CrumblingPlatform: " + name + " 缺少 Collider2D，玩家踩不上，请 Add Component -> Box Collider 2D");
        }
        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null)
        {
            throw new InvalidOperationException(
                "CrumblingPlatform: " + name + " 缺少 SpriteRenderer，请 Add Component -> Sprite Renderer");
        }
        if (shakeDuration < 0f || respawnDelay <= 0f)
        {
            throw new InvalidOperationException(
                "CrumblingPlatform: " + name + " 参数非法：shakeDuration 必须 >= 0（当前 " + shakeDuration
                + "），respawnDelay 必须 > 0（当前 " + respawnDelay + "）");
        }
        originalColor = spriteRenderer.color;
        homePosition = transform.localPosition;
        // 碰撞体禁用期间 bounds 不可靠，尺寸和偏移趁 Awake 一次取好，重生检测按记录值算
        Bounds bounds = ownCollider.bounds;
        homeColliderSize = bounds.size;
        homeColliderOffset = (Vector2)bounds.center - (Vector2)transform.position;
        respawnFilter = new ContactFilter2D();
        respawnFilter.useTriggers = false;
    }

    void OnCollisionEnter2D(Collision2D collision)
    {
        if (state != State.Idle)
        {
            return;
        }
        // 只认顶面踩踏：玩家脚底要贴着平台顶面，撞侧面或从下面顶到都不算。
        // 不用接触法线判断，因为碰撞回调里法线的朝向约定容易搞反，位置关系更直观
        if (collision.collider.bounds.min.y >= ownCollider.bounds.max.y - 0.15f)
        {
            state = State.Shaking;
            stateTimeLeft = shakeDuration;
            spriteRenderer.color = warningColor;
        }
    }

    void Update()
    {
        if (state == State.Shaking)
        {
            stateTimeLeft -= Time.deltaTime;
            // 抖动只是视觉预告，幅度要小到不把玩家晃下去
            transform.localPosition = homePosition
                + new Vector3(UnityEngine.Random.Range(-0.05f, 0.05f), 0f, 0f);
            if (stateTimeLeft <= 0f)
            {
                transform.localPosition = homePosition;
                state = State.Gone;
                stateTimeLeft = respawnDelay;
                ownCollider.enabled = false;
                spriteRenderer.enabled = false;
            }
        }
        else if (state == State.Gone)
        {
            stateTimeLeft -= Time.deltaTime;
            if (stateTimeLeft <= 0f && NothingRestingOnSpawnSpot())
            {
                state = State.Idle;
                ownCollider.enabled = true;
                spriteRenderer.enabled = true;
                spriteRenderer.color = originalColor;
            }
        }
    }

    // 玩家还压在重生位置上时直接复活，会把人顶飞或卡住，所以推迟到让开为止
    bool NothingRestingOnSpawnSpot()
    {
        Vector2 center = (Vector2)transform.position + homeColliderOffset;
        int hits = Physics2D.OverlapBox(center, homeColliderSize, 0f, respawnFilter, overlapBuffer);
        return hits == 0;
    }
}
