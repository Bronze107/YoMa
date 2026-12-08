using System;
using UnityEngine;
using UnityEngine.Tilemaps;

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

    [Header("蹬墙跳")]
    public float wallJumpUpVelocity = 12f;
    public float wallJumpAwayVelocity = 8f;
    // 蹬墙跳后移动输入失效的秒数，防止水平速度下一帧就被改掉、蹬墙等于没蹬
    public float wallJumpControlLockout = 0.15f;

    [Header("墙面滑落")]
    // 贴墙下落的速度上限，自由落体会越掉越快
    public float wallSlideSpeed = 3f;
    // 一次落地之间的滑落总时长预算，耗尽前只能自由落体，落地回满
    public float maxWallSlideTime = 2f;

    [Header("调试颜色")]
    public Color groundedColor = Color.white;
    public Color airColor = Color.red;

    [Header("掉落重生")]
    public float respawnY = -10f;

    Rigidbody2D rb;
    Collider2D ownCollider;
    SpriteRenderer spriteRenderer;
    bool isGrounded;
    // 本帧支撑脚下的刚体；静态地面（Tilemap）是速度为零的 Static 刚体，继承它无害
    Rigidbody2D groundRigidbody;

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
    float moveLockoutTime;
    float wallSlideTimeLeft;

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
            || maxDashes < 1 || dashSpeed <= 0f || dashDuration <= 0f
            || wallJumpUpVelocity <= 0f || wallJumpAwayVelocity <= 0f || wallJumpControlLockout < 0f
            || wallSlideSpeed <= 0f || maxWallSlideTime <= 0f)
        {
            throw new InvalidOperationException(
                "PlayerController: " + name + " 参数非法：maxJumps 必须 >= 1（当前 " + maxJumps + "，1 = 普通单跳），"
                + "coyoteTime 必须 >= 0（当前 " + coyoteTime + "），"
                + "maxDashes 必须 >= 1（当前 " + maxDashes + "），"
                + "dashSpeed/dashDuration 必须 > 0（当前 " + dashSpeed + " / " + dashDuration + "），"
                + "wallJumpUpVelocity/wallJumpAwayVelocity 必须 > 0（当前 "
                + wallJumpUpVelocity + " / " + wallJumpAwayVelocity + "），"
                + "wallJumpControlLockout 必须 >= 0（当前 " + wallJumpControlLockout + "），"
                + "wallSlideSpeed/maxWallSlideTime 必须 > 0（当前 "
                + wallSlideSpeed + " / " + maxWallSlideTime + "）");
        }
        // 刚体永不休眠：站着不动 0.5 秒就会入睡，之后可能出现"速度写进去了但一动不动"的假死
        rb.sleepMode = RigidbodySleepMode2D.NeverSleep;
        wallSlideTimeLeft = maxWallSlideTime;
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
        // 每个物理帧判定一次，跳跃/冲刺/蹬墙跳/调试颜色共用同一帧的结果
        isGrounded = UpdateGroundState();
        int wallPushDirection = CheckWallPushDirection();

        if (isGrounded)
        {
            // 落地即清零，不能只在起跳时清零：否则跳完落地再走下平台，会被误吞掉全部段数
            jumpsUsed = 0;
            dashesUsed = 0;
            timeSinceLeftGround = 0f;
            wallSlideTimeLeft = maxWallSlideTime;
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
                // 冲刺是更新的操作意图，立刻解除蹬墙跳残留的移动锁定
                moveLockoutTime = 0f;
            }
        }

        if (dashTimeLeft > 0f)
        {
            // 冲刺中速度整段锁死：不叠移动速度、不叠重力（每物理帧覆盖），中途不可变向
            dashTimeLeft -= Time.fixedDeltaTime;
            rb.velocity = dashDirection * dashSpeed;
        }
        else if (moveLockoutTime > 0f)
        {
            // 蹬墙跳后的锁定期不碰速度：保持蹬墙的水平分量，重力照常累积
            moveLockoutTime -= Time.fixedDeltaTime;
        }
        else
        {
            // 只改水平速度，垂直方向完全交给重力，否则会吞掉下落速度
            // 踩着移动平台时要叠加平台的水平速度：摩擦带不动这类角色——水平速度每帧被
            // 这里整体重写，摩擦冲量每步只能加 μ·g·dt 且攒不起来，人会以龟速被平台蹭走
            float carryX = (groundRigidbody != null) ? groundRigidbody.velocity.x : 0f;
            rb.velocity = new Vector2(moveInput * moveSpeed + carryX, rb.velocity.y);

            // 墙面滑落：朝墙按住、贴墙、正在下落时，把下落速度压到上限并扣预算
            bool pressingTowardWall = moveInput != 0f && Mathf.Sign(moveInput) == -wallPushDirection;
            if (wallPushDirection != 0 && !isGrounded && pressingTowardWall
                && rb.velocity.y < 0f && wallSlideTimeLeft > 0f)
            {
                wallSlideTimeLeft -= Time.fixedDeltaTime;
                if (rb.velocity.y < -wallSlideSpeed)
                {
                    rb.velocity = new Vector2(rb.velocity.x, -wallSlideSpeed);
                }
            }
        }

        if (jumpRequested)
        {
            jumpRequested = false;
            // 冲刺中不响应起跳，请求也不缓存到冲刺结束
            if (dashTimeLeft <= 0f)
            {
                if (wallPushDirection != 0 && !isGrounded)
                {
                    // 蹬墙跳是独立资源：不消耗也不重置跳跃/冲刺计数
                    rb.velocity = new Vector2(wallPushDirection * wallJumpAwayVelocity, wallJumpUpVelocity);
                    moveLockoutTime = wallJumpControlLockout;
                }
                else if (jumpsUsed < maxJumps)
                {
                    jumpsUsed++;
                    rb.velocity = new Vector2(rb.velocity.x, jumpVelocity);
                }
            }
        }

        if (transform.position.y < respawnY)
        {
            transform.position = spawnPosition;
            rb.velocity = Vector2.zero;
        }

        spriteRenderer.color = isGrounded ? groundedColor : airColor;
    }

    // 判定是否站在地面上，同时让物理服从同一条规则。
    // 压宽 ≤ 0.1 格的"搭边"不算支撑——但箱子锁了旋转，搭着一丝砖角物理就撑得住，
    // 人会悬停在砖角上卡死（贴墙下落撞到台阶转角时几乎必撞，松开按键也不会掉）。
    // 所以窄搭边除了不算支撑，还要把角色从砖角推开：判定说在空中，物理就不能说站着。
    bool UpdateGroundState()
    {
        groundRigidbody = null;
        ContactFilter2D filter = new ContactFilter2D();
        filter.useTriggers = false;
        int count = ownCollider.GetContacts(filter, contacts);
        Bounds bounds = ownCollider.bounds;

        bool foundNarrowSupport = false;
        float narrowSupportCenterX = 0f;

        for (int i = 0; i < count; i++)
        {
            // 只认"从脚底顶上来"的接触：法线竖直（排除擦墙的水平法线）且接触点在脚底（排除顶头）。
            bool verticalNormal = Mathf.Abs(contacts[i].normal.y) > 0.5f;
            bool atFeet = contacts[i].point.y <= bounds.min.y + 0.05f;
            if (!verticalNormal || !atFeet)
            {
                continue;
            }
            // 压宽必须按"接触的那块砖"算：TilemapCollider2D 是一个覆盖全图的碰撞体，
            // bounds 是所有砖块的并集，用它算压宽永远是角色全宽，宽窄判定和推开方向都会失效
            Collider2D other = (contacts[i].otherCollider == ownCollider)
                ? contacts[i].collider : contacts[i].otherCollider;
            float supportMinX;
            float supportMaxX;
            GetSupportXRange(contacts[i], other, out supportMinX, out supportMaxX);
            float supportWidth = Mathf.Min(supportMaxX, bounds.max.x)
                - Mathf.Max(supportMinX, bounds.min.x);
            if (supportWidth > 0.1f)
            {
                groundRigidbody = other.attachedRigidbody;
                return true;
            }
            if (!foundNarrowSupport)
            {
                foundNarrowSupport = true;
                narrowSupportCenterX = (supportMinX + supportMaxX) * 0.5f;
            }
        }

        if (foundNarrowSupport)
        {
            // 推开距离必须超过一帧朝墙压的位移，否则下一步又被压回砖角、继续悬停
            float away = (narrowSupportCenterX < bounds.center.x) ? 1f : -1f;
            transform.position += new Vector3(away * (moveSpeed * Time.fixedDeltaTime + 0.05f), 0f, 0f);
        }
        return false;
    }

    // 返回蹬墙跳的推离方向：墙在左返回 +1（往右蹬），墙在右返回 -1，没贴墙返回 0
    int CheckWallPushDirection()
    {
        ContactFilter2D filter = new ContactFilter2D();
        filter.useTriggers = false;
        int count = ownCollider.GetContacts(filter, contacts);
        Bounds bounds = ownCollider.bounds;
        for (int i = 0; i < count; i++)
        {
            // 侧墙接触 = 法线水平。box 与 box 的接触法线只会沿轴向，水平即侧面；
            // 脚底高度的侧面接触也要算：贴墙升到砖顶高度那一刻，正是靠它触发蹬墙跳
            if (Mathf.Abs(contacts[i].normal.x) > 0.5f)
            {
                // 接触点在身体哪一侧，墙就在哪一侧，推离方向与之相反
                return (contacts[i].point.x < bounds.center.x) ? 1 : -1;
            }
        }
        return 0;
    }

    // 支撑物在 x 轴上的范围。注意 TilemapCollider2D 的 bounds 是全图并集，
    // 必须用接触点所在砖格的范围，否则压宽永远是全宽、宽窄判定失效
    void GetSupportXRange(ContactPoint2D contact, Collider2D other, out float minX, out float maxX)
    {
        Tilemap tilemap = other.GetComponent<Tilemap>();
        if (tilemap != null)
        {
            Vector3Int cell = tilemap.WorldToCell(contact.point);
            minX = tilemap.CellToWorld(cell).x;
            maxX = tilemap.CellToWorld(cell + Vector3Int.one).x;
            return;
        }
        minX = other.bounds.min.x;
        maxX = other.bounds.max.x;
    }

}
