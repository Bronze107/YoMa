using System;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    [Header("手感参数")]
    public float moveSpeed = 6f;
    public float jumpVelocity = 12f;

    [Header("调试颜色")]
    public Color groundedColor = Color.white;
    public Color airColor = Color.red;

    [Header("掉落重生")]
    public float respawnY = -10f;

    Rigidbody2D rb;
    Collider2D ownCollider;
    SpriteRenderer spriteRenderer;
    bool isGrounded;

    // 接触点缓存由本组件独占，避免每物理帧产生 GC 分配
    ContactPoint2D[] contacts = new ContactPoint2D[16];
    Vector2 spawnPosition;
    float moveInput;
    bool jumpRequested;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        ownCollider = GetComponent<Collider2D>();
        if (ownCollider == null)
        {
            throw new InvalidOperationException(
                "PlayerController: " + name + " 缺少 Collider2D，地面检测无法工作，请先 Add Component -> Box Collider 2D");
        }
        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null)
        {
            throw new InvalidOperationException(
                "PlayerController: " + name + " 缺少 SpriteRenderer，调试颜色无法显示，请先 Add Component > Sprite Renderer");
        }
        spawnPosition = transform.position;
    }

    void Update()
    {
        moveInput = Input.GetAxisRaw("Horizontal");
        if (Input.GetButtonDown("Jump"))
        {
            jumpRequested = true;
        }
    }

    void FixedUpdate()
    {
        // 只改水平速度，垂直方向完全交给重力，否则会吞掉下落速度
        rb.velocity = new Vector2(moveInput * moveSpeed, rb.velocity.y);

        // 每个物理帧判定一次，跳跃和调试颜色共用同一帧的结果
        isGrounded = CheckGrounded();

        if (jumpRequested)
        {
            jumpRequested = false;
            if (isGrounded)
            {
                rb.velocity = new Vector2(rb.velocity.x, jumpVelocity);
            }
        }

        if (transform.position.y < respawnY)
        {
            transform.position = spawnPosition;
            rb.velocity = Vector2.zero;
        }

        spriteRenderer.color = isGrounded ? groundedColor : airColor;
    }

    bool CheckGrounded()
    {
        // 用接触点而不是重叠检测：重叠检测分不清"脚下有支撑"和"身体侧面贴着平台擦过去"。
        ContactFilter2D filter = new ContactFilter2D();
        filter.useTriggers = false;
        int count = ownCollider.GetContacts(filter, contacts);
        Bounds bounds = ownCollider.bounds;
        for (int i = 0; i < count; i++)
        {
            // 只认"从脚底顶上来"的接触才算支撑：法线竖直 且 接触点在脚底。
            // 两条缺一不可：擦墙时侧壁转角的接触点也在脚底高度，靠法线排除；
            // 顶头撞到上方平台时法线也是竖直的，靠接触点高度排除。
            bool verticalNormal = Mathf.Abs(contacts[i].normal.y) > 0.5f;
            bool atFeet = contacts[i].point.y <= bounds.min.y + 0.05f;
            if (verticalNormal && atFeet)
            {
                return true;
            }
        }
        return false;
    }
}
