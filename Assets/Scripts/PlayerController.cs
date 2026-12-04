using System;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    [Header("手感参数")]
    public float moveSpeed = 6f;
    public float jumpVelocity = 12f;
    // 两次落地之间最多起跳次数（含地面那一下），1 = 普通单跳
    public int maxJumps = 2;
    // 离地后第一跳（地面跳）的宽限秒数，超时未跳则地面跳作废、只剩空中跳
    public float coyoteTime = 0.1f;

    [Header("冲刺")]
    // 两次落地之间可用的冲刺次数
    public int maxDashes = 1;
    public float dashSpeed = 18f;
    public float dashDuration = 0.15f;
    public KeyCode dashKey = KeyCode.LeftShift;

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
    bool dashRequested;
    int jumpsUsed;
    float timeSinceLeftGround;
    int dashesUsed;
    float dashTimeLeft;
    Vector2 dashDirection;
    int lastMoveDirection = 1;
    float verticalInput;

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
        if (maxJumps < 1 || coyoteTime < 0f
            || maxDashes < 1 || dashSpeed <= 0f || dashDuration <= 0f)
        {
            throw new InvalidOperationException(
                "PlayerController: " + name + " 参数非法：maxJumps 必须 >= 1（当前 " + maxJumps + "，1 = 普通单跳），"
                + "coyoteTime 必须 >= 0（当前 " + coyoteTime + "），"
                + "maxDashes 必须 >= 1（当前 " + maxDashes + "），"
                + "dashSpeed/dashDuration 必须 > 0（当前 " + dashSpeed + " / " + dashDuration + "）");
        }
        spawnPosition = transform.position;
    }

    void Update()
    {
        moveInput = Input.GetAxisRaw("Horizontal");
        verticalInput = Input.GetAxisRaw("Vertical");
        if (moveInput != 0f)
        {
            lastMoveDirection = (moveInput > 0f) ? 1 : -1;
        }
        if (Input.GetButtonDown("Jump"))
        {
            jumpRequested = true;
        }
        if (Input.GetKeyDown(dashKey))
        {
            dashRequested = true;
        }
    }

    void FixedUpdate()
    {
        // 每个物理帧判定一次，跳跃/冲刺/调试颜色共用同一帧的结果
        isGrounded = CheckGrounded();

        if (isGrounded)
        {
            // 落地即清零，不能只在起跳时清零：否则跳完落地再走下平台，会被误吞掉全部段数
            jumpsUsed = 0;
            dashesUsed = 0;
            timeSinceLeftGround = 0f;
        }
        else
        {
            timeSinceLeftGround += Time.fixedDeltaTime;
            // 宽限超时且地面跳没用掉就作废：走神掉下平台只剩 maxJumps-1 段空中跳，coyote time 才有实际意义
            if (jumpsUsed == 0 && timeSinceLeftGround > coyoteTime)
            {
                jumpsUsed = 1;
            }
        }

        if (dashRequested)
        {
            // 无论是否在冲刺都消费请求，按住不放不会排队连冲
            dashRequested = false;
            if (dashTimeLeft <= 0f && dashesUsed < maxDashes)
            {
                dashesUsed++;
                // 方向取冲刺瞬间的方向键输入（斜向就冲斜向，归一化保证各方向速度一致）；没按方向键用最近朝向
                Vector2 inputDirection = new Vector2(moveInput, verticalInput);
                dashDirection = (inputDirection.sqrMagnitude > 0.001f)
                    ? inputDirection.normalized
                    : new Vector2(lastMoveDirection, 0f);
                dashTimeLeft = dashDuration;
            }
        }

        if (dashTimeLeft > 0f)
        {
            // 冲刺中速度整段锁死：不叠移动速度、不叠重力（每物理帧覆盖），中途不可变向
            dashTimeLeft -= Time.fixedDeltaTime;
            rb.velocity = dashDirection * dashSpeed;
        }
        else
        {
            // 只改水平速度，垂直方向完全交给重力，否则会吞掉下落速度
            rb.velocity = new Vector2(moveInput * moveSpeed, rb.velocity.y);
        }

        if (jumpRequested)
        {
            jumpRequested = false;
            // 冲刺中不响应起跳，请求也不缓存到冲刺结束
            if (dashTimeLeft <= 0f && jumpsUsed < maxJumps)
            {
                jumpsUsed++;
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
