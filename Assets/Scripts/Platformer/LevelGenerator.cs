using System;
using UnityEngine;
using UnityEngine.Tilemaps;

public class LevelGenerator : MonoBehaviour
{
    [Header("生成参数（seed 填 0 表示每次随机）")]
    public int seed = 0;
    public int levelLength = 120;
    public int minPlatformWidth = 5;
    public int maxPlatformWidth = 12;
    // 小缺口宽度范围（单跳直接过的那种）；上限由玩家跳跃能力校验，见 Awake
    public int minGapWidth = 2;
    public int maxGapWidth = 3;
    public int maxHeightOffset = 3;
    public int fillDepth = 5;

    [Header("新元素")]
    public MovingPlatform movingPlatformPrefab;
    public CrumblingPlatform crumblingPlatformPrefab;
    // 墙是障碍不是新路：高度被 maxStepUp 钳制，保证普通跳也翻得过去，蹬墙跳是更顺的翻法
    public int minWallHeight = 2;
    public int maxWallHeight = 3;

    [Header("引用")]
    public PlayerController player;
    public Tilemap tilemap;
    public TileBase groundTile;

    void Awake()
    {
        if (player == null || tilemap == null || groundTile == null)
        {
            throw new InvalidOperationException(
                "LevelGenerator: " + name + " 缺少引用，请把玩家、Tilemap、Ground Tile 都拖进 Inspector");
        }
        if (player.moveSpeed <= 0f || player.jumpVelocity <= 0f || player.maxJumps < 1)
        {
            throw new InvalidOperationException(
                "LevelGenerator: 玩家的 moveSpeed/jumpVelocity 必须 > 0、maxJumps >= 1，否则推导不出关卡安全上限");
        }

        // ---- 按玩家实际参数推导生成上限：玩家调了手感，这里自动跟着变 ----
        Rigidbody2D playerRb = player.GetComponent<Rigidbody2D>();
        float gravity = Mathf.Abs(Physics2D.gravity.y) * playerRb.gravityScale;
        if (gravity <= 0f)
        {
            throw new InvalidOperationException(
                "LevelGenerator: 玩家刚体 Gravity Scale = " + playerRb.gravityScale + "，重力为 0，推导不出关卡安全上限");
        }
        // 单跳：滞空 2v/g，跨距 = 滞空 × 水平速度，攀爬 = v²/(2g)
        float airtime = 2f * player.jumpVelocity / gravity;
        float singleJumpDistance = player.moveSpeed * airtime;
        float jumpHeight = player.jumpVelocity * player.jumpVelocity / (2f * gravity);
        // 每一跳都留余量：跨距打 8 折，攀爬按段数叠加后打 7 折，起跳/落脚误差吃不破产
        int maxHopSpan = Mathf.RoundToInt(singleJumpDistance * 0.8f);
        int maxStepUp = Mathf.RoundToInt(jumpHeight * player.maxJumps * 0.7f);
        // 大缺口不靠单跳硬过：用踏板拆成多跳，但整段宽度仍给上限
        int largeGapMin = maxHopSpan + 1;
        int largeGapMax = Mathf.RoundToInt(singleJumpDistance * 1.4f);

        if (levelLength < 1 || minPlatformWidth < 1 || minPlatformWidth > maxPlatformWidth
            || minGapWidth < 1 || minGapWidth > maxGapWidth || maxGapWidth > maxHopSpan - 1
            || fillDepth < 1 || maxHeightOffset < 0 || maxStepUp < 1 || largeGapMin > largeGapMax)
        {
            throw new InvalidOperationException(
                "LevelGenerator: 生成参数非法。需要 levelLength >= 1、"
                + "1 <= minPlatformWidth <= maxPlatformWidth、"
                + "1 <= minGapWidth <= maxGapWidth <= " + (maxHopSpan - 1) + "、"
                + "fillDepth >= 1、maxHeightOffset >= 0。"
                + "当前按玩家能力推导：maxHopSpan=" + maxHopSpan + "（小缺口上限 " + (maxHopSpan - 1) + "）、"
                + "maxStepUp=" + maxStepUp + "、大缺口 " + largeGapMin + "-" + largeGapMax);
        }

        if (movingPlatformPrefab == null || crumblingPlatformPrefab == null)
        {
            throw new InvalidOperationException(
                "LevelGenerator: " + name + " 缺少新元素 prefab，请把移动平台和消失平台的 prefab 都拖进 Inspector");
        }
        if (minWallHeight < 1 || minWallHeight > maxWallHeight)
        {
            throw new InvalidOperationException(
                "LevelGenerator: 需要 1 <= minWallHeight <= maxWallHeight，当前 " + minWallHeight + "-" + maxWallHeight);
        }
        if (maxStepUp < minWallHeight)
        {
            throw new InvalidOperationException(
                "LevelGenerator: 玩家跳跃能力推导出的 maxStepUp=" + maxStepUp + " 小于 minWallHeight="
                + minWallHeight + "，墙会生成得翻不过去，请调低 minWallHeight 或增强玩家跳跃");
        }
        if (tilemap.cellSize.x <= 0f || tilemap.cellSize.y <= 0f)
        {
            throw new InvalidOperationException("LevelGenerator: Tilemap 的 cellSize 必须为正，当前 " + tilemap.cellSize);
        }

        // prefab 没实例化时 bounds 无效，宽度从根节点 BoxCollider2D.size 乘缩放推算，再换算成格数
        BoxCollider2D movingBox = movingPlatformPrefab.GetComponent<BoxCollider2D>();
        if (movingBox == null)
        {
            throw new InvalidOperationException(
                "LevelGenerator: 移动平台 prefab 必须在根节点挂 BoxCollider2D，行程宽度按它推算");
        }
        int movingPlatformWidth = Mathf.Max(1, Mathf.RoundToInt(
            movingBox.size.x * movingBox.transform.lossyScale.x / tilemap.cellSize.x));

        int actualSeed = (seed == 0) ? Environment.TickCount : seed;
        // 打出种子和推导值：图好图坏都能原样重跑，调参时也看得见上限从哪来
        Debug.Log("LevelGenerator: 使用种子 " + actualSeed + "，推导 hop=" + maxHopSpan
            + " climb=" + maxStepUp + " 大缺口=" + largeGapMin + "-" + largeGapMax);

        System.Random rng = new System.Random(actualSeed);
        // 清掉手动摆的旧砖块，保证最终地形完全由本次生成决定
        tilemap.ClearAllTiles();

        // 前 1/5 是平缓教学区；难度随 x 增长，控制大缺口和立面台阶的出现概率
        int tutorialLength = levelLength / 5;

        int x = 0;
        int surfaceY = 0;
        int lastGroundY = 0;
        bool generatingGround = true;

        while (x < levelLength)
        {
            double difficulty = (double)x / levelLength;

            if (generatingGround)
            {
                int width = rng.Next(minPlatformWidth, maxPlatformWidth + 1);
                FillGround(x, width, surfaceY, fillDepth);
                lastGroundY = surfaceY;
                x += width;

                // 墙壁：1 格宽的砖柱立在地表段中间，两侧各留至少 1 格立足点
                if (x >= tutorialLength && width >= 4 && rng.NextDouble() < difficulty * 0.6)
                {
                    int wallHeight = rng.Next(minWallHeight, Mathf.Min(maxWallHeight, maxStepUp) + 1);
                    int wallX = x - width + rng.Next(1, width - 1);
                    FillGround(wallX, 1, surfaceY + wallHeight, wallHeight);
                }

                // 高度摆动：教学区 ±1，之后按概率放宽到 ±2 或立面台阶（maxStepUp）
                int stepMax = 1;
                if (x >= tutorialLength)
                {
                    int roll = rng.Next(100);
                    if (roll < difficulty * 60) stepMax = 2;
                    if (roll < difficulty * 20) stepMax = maxStepUp;
                }
                // 钳制在起点附近，防止随机游走越漂越远
                surfaceY = Mathf.Clamp(surfaceY + rng.Next(-stepMax, stepMax + 1), -maxHeightOffset, maxHeightOffset);
            }
            else if (x >= tutorialLength && rng.NextDouble() < difficulty)
            {
                int gapWidth = rng.Next(largeGapMin, largeGapMax + 1);
                double roll = rng.NextDouble();

                if (roll < difficulty * 0.4)
                {
                    // 移动平台：摆在缺口正中，行程两端正好贴住两侧崖边；缺口太窄摆不下就加宽
                    gapWidth = Math.Max(gapWidth, movingPlatformWidth + 2);
                    Vector3 center = tilemap.GetCellCenterWorld(new Vector3Int(x + gapWidth / 2, lastGroundY, 0));
                    MovingPlatform platform = Instantiate(movingPlatformPrefab, center, Quaternion.identity);
                    platform.travelDistance = (gapWidth - movingPlatformWidth) * tilemap.cellSize.x;
                }
                else if (roll < difficulty * 0.8)
                {
                    // 消失平台：踏板间隔照旧，但每块踏板换成会碎的 prefab；
                    // 碎掉不补，掉下缺口由玩家的掉落重生兜底
                    int intervals = (gapWidth + maxHopSpan) / maxHopSpan;
                    for (int k = 1; k < intervals; k++)
                    {
                        int sx = (x - 1) + k * maxHopSpan;
                        Vector3 center = tilemap.GetCellCenterWorld(new Vector3Int(sx, lastGroundY, 0));
                        Instantiate(crumblingPlatformPrefab, center, Quaternion.identity);
                    }
                }
                else
                {
                    // 砖踏板：每隔 maxHopSpan 放一块，把整段拆成多跳，最后一跳自动 ≤ maxHopSpan
                    int intervals = (gapWidth + maxHopSpan) / maxHopSpan;
                    for (int k = 1; k < intervals; k++)
                    {
                        int sx = (x - 1) + k * maxHopSpan;
                        int stoneWidth = Math.Min(rng.Next(1, 3), x + gapWidth - sx);
                        // 踏板与起跳侧同高；两侧落差由高度摆动规则保证不越界
                        FillGround(sx, stoneWidth, lastGroundY, 2);
                    }
                }
                x += gapWidth;
            }
            else
            {
                int gapWidth = rng.Next(minGapWidth, maxGapWidth + 1);
                // 静止小平台：缺口上空悬浮 2~3 格砖，给一条从更高处跨过去的路线
                if (x >= tutorialLength && rng.NextDouble() < difficulty * 0.5)
                {
                    int platWidth = Math.Min(rng.Next(2, 4), gapWidth);
                    int platX = x + (gapWidth - platWidth) / 2;
                    FillGround(platX, platWidth, lastGroundY + rng.Next(1, 3), 2);
                }
                x += gapWidth;
            }
            generatingGround = !generatingGround;
        }

        // UsedByComposite 的砖块碰撞体改砖后不会立即重建合成轮廓；
        // 不补这一句，物理轮廓会停在生成前的几何上，砖缝里的残留面会挂住角色
        CompositeCollider2D composite = tilemap.GetComponent<CompositeCollider2D>();
        if (composite != null)
        {
            composite.GenerateGeometry();
        }
    }

    void FillGround(int startX, int width, int surfaceY, int depth)
    {
        for (int x = startX; x < startX + width; x++)
        {
            for (int y = surfaceY; y > surfaceY - depth; y--)
            {
                tilemap.SetTile(new Vector3Int(x, y, 0), groundTile);
            }
        }
    }
}
