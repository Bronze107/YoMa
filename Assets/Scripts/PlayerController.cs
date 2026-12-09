using System;
using UnityEngine;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    [Header("手感参数")]
    public float moveSpeed = 6f;
    // 跑动模型（Celeste 式）：低于目标速度按 runAccel 加速，高于目标且与输入同向
    // 按 runReduce 缓慢衰减——冲刺/蹬墙跳攒下的超速不瞬间钳回，而是自然流失
    public float runAccel = 65f;
    public float runReduce = 26f;
    // 空中只折加速/衰减、不折目标速度：目标打折会让空中极速低于
    // LevelGenerator 按 moveSpeed 推导的 maxHopSpan，关卡安全余量被吃掉
    [Range(0f, 1f)]
    public float airMult = 0.65f;
    public float jumpVelocity = 12f;
    // 两次落地之间最多起跳次数（含地面那一下），1 = 普通单跳
    public int maxJumps = 2;
    // 离地后第一跳（地面跳）的宽限秒数，超时未跳则地面跳作废、只剩空中跳
    public float coyoteTime = 0.1f;
    // 起跳缓冲：按下跳后 0.1 秒内只要起跳条件满足就立即起跳。
    // 冲刺期间的按跳靠它存活——没有缓冲就会被"冲刺中不响应起跳"规则吞掉
    public float jumpBufferTime = 0.1f;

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

    // F10 切换；画在 FixedUpdate 里，Game 视图开 Gizmos 才可见
    bool showMomentumDebug = true;

    [Header("掉落重生")]
    public float respawnY = -10f;

    Rigidbody2D rb;
    Collider2D ownCollider;
    SpriteRenderer spriteRenderer;
    bool isGrounded;
    // 本帧支撑脚下的刚体；静态地面（Tilemap）是速度为零的 Static 刚体，继承它无害
    Rigidbody2D groundRigidbody;
    // 最后踩到的平台的水平动量，着地期间持续刷新，离地后保留到落地。
    // 水平速度每帧被整体重写，若只在着地时叠加平台速度，跳起/走出边缘的动量
    // 会在下一个物理帧被抹掉，玩家看到的是垂直起跳，继承形同虚设
    float platformMomentumX;
    // 自有的水平速度分量（不含平台动量）。空中按跑动模型独立演化，落地时从
    // 实际速度相对平台的部分重建，保证动量与自有速度的分账始终对得上
    float runVx;

    // 接触点缓存由本组件独占，避免每物理帧产生 GC 分配
    ContactPoint2D[] contacts = new ContactPoint2D[16];
    Vector2 spawnPosition;
    float moveInput;
    float jumpBufferLeft;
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
        if (maxJumps < 1 || coyoteTime < 0f || jumpBufferTime < 0f
            || maxDashes < 1 || dashSpeed <= 0f || dashDuration <= 0f
            || wallJumpUpVelocity <= 0f || wallJumpAwayVelocity <= 0f || wallJumpControlLockout < 0f
            || wallSlideSpeed <= 0f || maxWallSlideTime <= 0f
            || runAccel <= 0f || runReduce <= 0f || airMult <= 0f || airMult > 1f)
        {
            throw new InvalidOperationException(
                "PlayerController: " + name + " 参数非法：maxJumps 必须 >= 1（当前 " + maxJumps + "，1 = 普通单跳），"
                + "coyoteTime/jumpBufferTime 必须 >= 0（当前 " + coyoteTime + " / " + jumpBufferTime + "），"
                + "maxDashes 必须 >= 1（当前 " + maxDashes + "），"
                + "dashSpeed/dashDuration 必须 > 0（当前 " + dashSpeed + " / " + dashDuration + "），"
                + "wallJumpUpVelocity/wallJumpAwayVelocity 必须 > 0（当前 "
                + wallJumpUpVelocity + " / " + wallJumpAwayVelocity + "），"
                + "wallJumpControlLockout 必须 >= 0（当前 " + wallJumpControlLockout + "），"
                + "wallSlideSpeed/maxWallSlideTime 必须 > 0（当前 "
                + wallSlideSpeed + " / " + maxWallSlideTime + "），"
                + "runAccel/runReduce 必须 > 0（当前 " + runAccel + " / " + runReduce + "），"
                + "airMult 必须在 (0, 1] 内（当前 " + airMult + "）");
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
            jumpBufferLeft = jumpBufferTime;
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
            // 落到静态地面时归零：平台上攒的动量不能带进下一跳
            platformMomentumX = (groundRigidbody != null) ? groundRigidbody.velocity.x : 0f;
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
                // 冲刺的水平分量记为自有速度：冲刺结束还在空中时，跑动模型从它
                // 继续按 RunReduce 衰减，而不是下一帧闪跳回跑速
                runVx = dashDirection.x * dashSpeed;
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
            if (isGrounded)
            {
                // 地面：跑动模型作用在相对速度上，再叠加平台速度。显式叠加是因为
                // 摩擦带不动这类角色——速度每帧被这里重写，摩擦冲量每步只能加
                // μ·g·dt 且攒不起来，人会以龟速被平台蹭走
                float platformVx = (groundRigidbody != null) ? groundRigidbody.velocity.x : 0f;
                runVx = RunApproach(rb.velocity.x - platformVx, moveInput * moveSpeed);
                rb.velocity = new Vector2(runVx + platformVx, rb.velocity.y);
            }
            else
            {
                // 空中：自有速度走跑动模型，离地前的平台动量保留到落地
                runVx = RunApproach(runVx, moveInput * moveSpeed);
                rb.velocity = new Vector2(runVx + platformMomentumX, rb.velocity.y);
            }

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

        // 起跳缓冲在冲刺期间冻结：冲刺中按下的跳等冲刺一结束立即生效，
        // 否则冲刺尾段的按键被吞掉，表现为"冲刺之后有时候无法起跳"。
        // 缓冲只在成功起跳时清零——落地前按跳、落地即跳的经典手感由此免费获得
        if (dashTimeLeft <= 0f)
        {
            jumpBufferLeft -= Time.fixedDeltaTime;
        }

        if (jumpBufferLeft > 0f && dashTimeLeft <= 0f)
        {
            if (wallPushDirection != 0 && !isGrounded)
            {
                // 蹬墙跳是独立资源：不消耗也不重置跳跃/冲刺计数
                jumpBufferLeft = 0f;
                rb.velocity = new Vector2(wallPushDirection * wallJumpAwayVelocity, wallJumpUpVelocity);
                // 蹬墙跳的水平速度记为自有速度起点，之后按 RunReduce 自然衰减；
                // 之前的平台动量必须清零，否则下一帧叠加回来把人推回墙面
                runVx = wallPushDirection * wallJumpAwayVelocity;
                platformMomentumX = 0f;
                moveLockoutTime = wallJumpControlLockout;
            }
            else if (jumpsUsed < maxJumps)
            {
                jumpBufferLeft = 0f;
                jumpsUsed++;
                rb.velocity = new Vector2(rb.velocity.x, jumpVelocity);
            }
        }

        if (transform.position.y < respawnY)
        {
            transform.position = spawnPosition;
            rb.velocity = Vector2.zero;
            // 掉落时身上可能还带着平台的动量或冲刺残速，不清零的话重生后第一段空中会朝旧方向漂
            platformMomentumX = 0f;
            runVx = 0f;
        }

        spriteRenderer.color = isGrounded ? groundedColor : airColor;
        DrawMomentumDebug();
    }

    // Celeste 式水平速度逼近：低于目标用 runAccel 加速；高于目标且与输入同向用更慢
    // 的 runReduce 衰减（冲刺/蹬墙跳攒的超速由此自然流失）；松开方向键（目标为零）
    // 永远走加速分支——放手刹得比推方向时的超速衰减更快。空中加减速乘 airMult
    float RunApproach(float current, float target)
    {
        bool aboveTarget = Mathf.Abs(current) > Mathf.Abs(target)
            && Mathf.Sign(current) == Mathf.Sign(target);
        float rate = (aboveTarget ? runReduce : runAccel) * (isGrounded ? 1f : airMult);
        return Mathf.MoveTowards(current, target, rate * Time.fixedDeltaTime);
    }

    // 绿色箭头 = 实际水平速度，黄色箭头 = 其中来自平台动量的部分。
    // 两条箭头同长说明动量就是全部速度（平台上没按键），黄条消失说明动量已清零
    void DrawMomentumDebug()
    {
        if (Input.GetKeyDown(KeyCode.F10))
        {
            showMomentumDebug = !showMomentumDebug;
        }
        if (!showMomentumDebug)
        {
            return;
        }
        Vector3 origin = transform.position;
        DrawVelocityArrow(origin, rb.velocity.x, Color.green);
        DrawVelocityArrow(origin + Vector3.up * 0.2f, platformMomentumX, Color.yellow);
    }

    // 比例 1 格 = 2 u/s；速度接近零时不画，避免箭头头部除零
    static void DrawVelocityArrow(Vector3 origin, float vx, Color color)
    {
        if (Mathf.Abs(vx) < 0.01f)
        {
            return;
        }
        Vector3 vector = new Vector3(vx * 0.5f, 0f, 0f);
        Vector3 end = origin + vector;
        Debug.DrawLine(origin, end, color);
        Vector3 headBase = end - vector.normalized * 0.15f;
        Vector3 spread = new Vector3(0f, 0.07f, 0f);
        Debug.DrawLine(end, headBase + spread, color);
        Debug.DrawLine(end, headBase - spread, color);
    }

    // 数值标签跟随角色头顶，和箭头同开同关（F10）；OnGUI 的 y 轴从顶部起算，要翻转
    void OnGUI()
    {
        if (!showMomentumDebug)
        {
            return;
        }
        Vector3 screenPos = Camera.main.WorldToScreenPoint(transform.position + Vector3.up * 0.6f);
        string text = "vx " + rb.velocity.x.ToString("F2")
            + "  momentum " + platformMomentumX.ToString("F2");
        GUI.Label(new Rect(screenPos.x + 10f, Screen.height - screenPos.y, 220f, 24f), text);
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
        float narrowSupportVx = 0f;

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
                Rigidbody2D supportRb = other.attachedRigidbody;
                narrowSupportVx = (supportRb != null) ? supportRb.velocity.x : 0f;
            }
        }

        if (foundNarrowSupport)
        {
            float away = (narrowSupportCenterX < bounds.center.x) ? 1f : -1f;
            // 跑动跨出边缘时也会短暂处于窄搭边状态，此时相对支撑物已在自行离开，
            // 再瞬移一步就是肉眼可见的闪现；只有悬停风险（相对速度为零或朝向
            // 支撑物，即站定或朝墙压）才需要推开
            float relativeVx = rb.velocity.x - narrowSupportVx;
            if (relativeVx * away < 0.05f)
            {
                // 推开距离必须超过一帧朝墙压的位移，否则下一步又被压回砖角、继续悬停
                transform.position += new Vector3(away * (moveSpeed * Time.fixedDeltaTime + 0.05f), 0f, 0f);
            }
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
