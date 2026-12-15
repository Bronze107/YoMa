using System;
using UnityEngine;

// 卷轴动作玩家：X/Y 交给物理（走跑、跳跃、冲刺），Z 深度由 DepthActor 手动推进。
// 状态每物理帧从输入和物理事实推导，不维护迁移历史——加状态 = 加枚举 + 加一个条件。
// 受击锁操作这类"强制状态"出现时再引入强制覆盖，现在不预留
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(DepthActor))]
public class BrawlerPlayer : MonoBehaviour
{
    public enum PlayerState
    {
        Idle,
        Walk,
        Run,
        Dash,
        Jump,
        Crouch
    }

    [Header("移动")]
    public float walkSpeed = 3f;
    public float runSpeed = 6f;
    public float crouchSpeed = 1.5f;
    // 水平/深度两轴共用的加减速：目标速度靠它过渡，顺带让冲刺攒下的超速自然衰减回目标值
    public float accel = 40f;

    [Header("跳跃")]
    public float jumpVelocity = 11f;
    // 离地后仍可按地面跳的宽限秒数
    public float coyoteTime = 0.1f;
    // 起跳缓冲：按下跳后这段时间内条件一满足就立即起跳
    public float jumpBufferTime = 0.1f;

    [Header("冲刺")]
    public float dashSpeed = 14f;
    public float dashDuration = 0.15f;
    // 两次落地之间可用的冲刺次数
    public int maxDashes = 1;

    [Header("武器")]
    // Weapon 子组件拖进来，数字键 1..N 切换；攻击交给当前选中的那把
    public Weapon[] weapons;

    [Header("按键")]
    public KeyCode runKey = KeyCode.LeftShift;
    public KeyCode dashKey = KeyCode.LeftControl;
    public KeyCode crouchKey = KeyCode.C;
    public KeyCode attackKey = KeyCode.J;

    [Header("运行时状态（只读，方便调试看数）")]
    public PlayerState state = PlayerState.Idle;

    Rigidbody2D rb;
    Collider2D ownCollider;
    DepthActor depthActor;

    // 接触点缓存由本组件独占，避免每物理帧产生 GC 分配
    ContactPoint2D[] contacts = new ContactPoint2D[16];

    bool isGrounded;
    float moveX;
    float moveZ;
    bool runHeld;
    bool crouchHeld;
    bool dashRequested;
    bool attackRequested;
    float jumpBufferLeft;
    bool groundJumpAvailable;
    float timeSinceLeftGround;
    int dashesUsed;
    float dashTimeLeft;
    // x = 水平方向，y = 深度方向（不是竖直！竖直归跳跃/重力）
    Vector2 dashDirection;
    float depthVelocity;
    int lastMoveDirection = 1;
    int activeWeaponIndex;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        ownCollider = GetComponent<Collider2D>();
        depthActor = GetComponent<DepthActor>();

        if (walkSpeed <= 0f || runSpeed <= 0f || crouchSpeed <= 0f || accel <= 0f
            || jumpVelocity <= 0f || coyoteTime < 0f || jumpBufferTime < 0f
            || dashSpeed <= 0f || dashDuration <= 0f || maxDashes < 1)
        {
            throw new InvalidOperationException(
                "BrawlerPlayer: " + name + " 参数非法：walkSpeed/runSpeed/crouchSpeed/accel/jumpVelocity/"
                + "dashSpeed/dashDuration 必须 > 0（当前 " + walkSpeed + " / " + runSpeed + " / " + crouchSpeed
                + " / " + accel + " / " + jumpVelocity + " / " + dashSpeed + " / " + dashDuration + "），"
                + "coyoteTime/jumpBufferTime 必须 >= 0（当前 " + coyoteTime + " / " + jumpBufferTime + "），"
                + "maxDashes 必须 >= 1（当前 " + maxDashes + "）");
        }
        if (weapons == null || weapons.Length == 0)
        {
            throw new InvalidOperationException(
                "BrawlerPlayer: " + name + " 的 weapons 至少要拖一把 Weapon 子组件进来，攻击没武器可交");
        }
        for (int i = 0; i < weapons.Length; i++)
        {
            if (weapons[i] == null)
            {
                throw new InvalidOperationException(
                    "BrawlerPlayer: " + name + " 的 weapons[" + i + "] 是空槽，要么拖 Weapon 进来要么删掉这个槽位");
            }
        }

        // 旋转锁死：跑动/跳跃不该把人撞转圈。刚体永不休眠：站着不动 0.5 秒就会入睡，
        // 之后可能出现"速度写进去了但一动不动"的假死
        rb.freezeRotation = true;
        rb.sleepMode = RigidbodySleepMode2D.NeverSleep;
    }

    void Update()
    {
        moveX = Input.GetAxisRaw("Horizontal");
        moveZ = Input.GetAxisRaw("Vertical");
        if (moveX != 0f)
        {
            lastMoveDirection = (moveX > 0f) ? 1 : -1;
        }
        runHeld = Input.GetKey(runKey);
        crouchHeld = Input.GetKey(crouchKey);
        if (Input.GetButtonDown("Jump"))
        {
            jumpBufferLeft = jumpBufferTime;
        }
        if (Input.GetKeyDown(dashKey))
        {
            dashRequested = true;
        }
        if (Input.GetKeyDown(attackKey) || Input.GetMouseButtonDown(0))
        {
            attackRequested = true;
        }
        for (int i = 0; i < weapons.Length; i++)
        {
            if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i)))
            {
                activeWeaponIndex = i;
            }
        }
    }

    void FixedUpdate()
    {
        isGrounded = CheckGrounded();
        if (isGrounded)
        {
            groundJumpAvailable = true;
            dashesUsed = 0;
            timeSinceLeftGround = 0f;
        }
        else
        {
            timeSinceLeftGround += Time.fixedDeltaTime;
            // 宽限超时地面跳作废：走神掉下台子就只剩起跳缓冲能救
            if (timeSinceLeftGround > coyoteTime)
            {
                groundJumpAvailable = false;
            }
        }

        if (dashRequested)
        {
            // 无论是否在冲刺都消费请求，按住不放不会排队连冲
            dashRequested = false;
            // 下蹲中不给冲：下蹲是减速姿态，和冲刺叠出"滑铲"属于新动作，不属于这个原型
            if (dashTimeLeft <= 0f && !crouchHeld && dashesUsed < maxDashes)
            {
                StartDash();
            }
        }

        bool jumpedThisFrame = false;
        if (dashTimeLeft > 0f)
        {
            TickDash();
        }
        else
        {
            // 起跳缓冲在冲刺期间冻结：冲刺中按下的跳等冲刺一结束立即生效，
            // 否则冲刺尾段的按键被吞掉，表现为"冲刺之后有时候跳不起来"
            jumpBufferLeft -= Time.fixedDeltaTime;
            if (jumpBufferLeft > 0f && groundJumpAvailable)
            {
                jumpBufferLeft = 0f;
                groundJumpAvailable = false;
                rb.velocity = new Vector2(rb.velocity.x, jumpVelocity);
                jumpedThisFrame = true;
            }
            ApplyMovement();
        }

        if (attackRequested)
        {
            attackRequested = false;
            weapons[activeWeaponIndex].TryAttack(transform.position, lastMoveDirection, depthActor.Depth);
        }

        state = ResolveState(jumpedThisFrame);
        depthActor.VisualRenderer.flipX = lastMoveDirection < 0;
    }

    // 条件推导状态。加状态 = 加枚举 + 在这里加一个条件分支，各分支互不影响
    PlayerState ResolveState(bool jumpedThisFrame)
    {
        if (dashTimeLeft > 0f)
        {
            return PlayerState.Dash;
        }
        // 起跳当帧人还没离地，不看 isGrounded 会闪回地面态
        if (jumpedThisFrame || !isGrounded)
        {
            return PlayerState.Jump;
        }
        if (crouchHeld)
        {
            return PlayerState.Crouch;
        }
        bool hasMoveInput = moveX != 0f || moveZ != 0f;
        if (hasMoveInput && runHeld)
        {
            return PlayerState.Run;
        }
        if (hasMoveInput)
        {
            return PlayerState.Walk;
        }
        return PlayerState.Idle;
    }

    void StartDash()
    {
        dashesUsed++;
        // 方向取按下瞬间的输入：斜向就冲斜向（x 水平、y 深度，归一化保证各方向速度一致）；
        // 没按方向键用最近朝向
        Vector2 inputDirection = new Vector2(moveX, moveZ);
        dashDirection = (inputDirection.sqrMagnitude > 0.001f)
            ? inputDirection.normalized
            : new Vector2(lastMoveDirection, 0f);
        dashTimeLeft = dashDuration;
    }

    void TickDash()
    {
        dashTimeLeft -= Time.fixedDeltaTime;
        // 冲刺期间速度整段锁死：不叠移动、不叠重力（y 钳 0），中途不可变向
        rb.velocity = new Vector2(dashDirection.x * dashSpeed, 0f);
        depthActor.MoveDepth(dashDirection.y * dashSpeed * Time.fixedDeltaTime);
    }

    void ApplyMovement()
    {
        float speed = (crouchHeld && isGrounded) ? crouchSpeed : (runHeld ? runSpeed : walkSpeed);
        Vector2 input = new Vector2(moveX, moveZ);
        if (input.sqrMagnitude > 1f)
        {
            // 斜向（水平+深度）不比单轴快
            input.Normalize();
        }
        // 只动水平速度，竖直完全交给重力，否则会吞掉下落速度
        rb.velocity = new Vector2(
            Mathf.MoveTowards(rb.velocity.x, input.x * speed, accel * Time.fixedDeltaTime),
            rb.velocity.y);
        depthVelocity = Mathf.MoveTowards(depthVelocity, input.y * speed, accel * Time.fixedDeltaTime);
        depthActor.MoveDepth(depthVelocity * Time.fixedDeltaTime);
    }

    // 站没站在地面上，只认"从脚底顶上来"的接触
    bool CheckGrounded()
    {
        ContactFilter2D filter = new ContactFilter2D();
        filter.useTriggers = false;
        int count = ownCollider.GetContacts(filter, contacts);
        Bounds bounds = ownCollider.bounds;
        for (int i = 0; i < count; i++)
        {
            // 法线竖直（排除擦墙）且接触点在脚底（排除顶头）。法线取绝对值不看方向：
            // 脚底高度这一条已经把顶头排除，不用赌 Unity 2D 接触法线的朝向约定
            bool verticalNormal = Mathf.Abs(contacts[i].normal.y) > 0.5f;
            bool atFeet = contacts[i].point.y <= bounds.min.y + 0.05f;
            if (verticalNormal && atFeet)
            {
                return true;
            }
        }
        return false;
    }

    // 状态/深度标签跟随头顶，方便在 Game 视图直接验证状态机。OnGUI 的 y 轴从顶部起算，要翻转。
    // 锚点取视觉节点：根节点是物理位置、不随深度抬高，锚它标签会留在原地不跟人走
    void OnGUI()
    {
        // 调试标签画不出来不该抛异常：场景没配 Tag 为 MainCamera 的相机、或停止播放时
        // 相机先被销毁而 OnGUI 还在触发，都属于标签无处可投的正常情况
        Camera mainCamera = Camera.main;
        if (mainCamera == null)
        {
            return;
        }
        Vector3 screenPos = mainCamera.WorldToScreenPoint(depthActor.visual.position + Vector3.up * 1.2f);
        string text = state + "  z " + depthActor.Depth.ToString("F2");
        GUI.Label(new Rect(screenPos.x + 10f, Screen.height - screenPos.y, 220f, 24f), text);
    }
}
