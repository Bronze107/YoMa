using System;
using UnityEngine;
using UnityEngine.Tilemaps;

public class LevelGenerator : MonoBehaviour
{
    // 缺口宽度硬上限。推导：滞空时间 ≈ 2×jumpVelocity/(gravityScale×9.81) = 2×12/(3×9.81) ≈ 0.82 秒，
    // 水平距离 ≈ 0.82 × moveSpeed(6) ≈ 4.9 格；缺口还要留出起跳和落脚余量，故取 3。
    // PlayerController 的 moveSpeed/jumpVelocity 或玩家刚体的 Gravity Scale 一旦改动，这里必须重算。
    // 推导按单跳算，是最保守情况；maxJumps（段数跳）只会增强跨越能力，不需要因此重算。
    const int MaxGapWidth = 3;

    [Header("生成参数（seed 填 0 表示每次随机）")]
    public int seed = 0;
    public int levelLength = 120;
    public int minPlatformWidth = 5;
    public int maxPlatformWidth = 12;
    public int minGapWidth = 2;
    public int maxGapWidth = 3;
    public int maxHeightOffset = 3;
    public int fillDepth = 5;

    [Header("Tilemap 引用")]
    public Tilemap tilemap;
    public TileBase groundTile;

    void Awake()
    {
        if (tilemap == null || groundTile == null)
        {
            throw new InvalidOperationException(
                "LevelGenerator: " + name + " 缺少 Tilemap 或 Ground Tile 引用，请在 Inspector 里拖入");
        }

        int gapCap = Math.Min(maxGapWidth, MaxGapWidth);
        if (levelLength < 1 || minPlatformWidth < 1 || minPlatformWidth > maxPlatformWidth
            || minGapWidth < 1 || minGapWidth > gapCap
            || fillDepth < 1 || maxHeightOffset < 0)
        {
            throw new InvalidOperationException(
                "LevelGenerator: 生成参数非法，需要 levelLength >= 1、"
                + "1 <= minPlatformWidth <= maxPlatformWidth、"
                + "1 <= minGapWidth <= " + gapCap + "（缺口硬上限）、"
                + "fillDepth >= 1、maxHeightOffset >= 0");
        }

        int actualSeed = (seed == 0) ? Environment.TickCount : seed;
        // 打出实际种子，随机到好图或坏图都能原样重跑
        Debug.Log("LevelGenerator: 使用种子 " + actualSeed);

        System.Random rng = new System.Random(actualSeed);
        // 清掉手动摆的旧砖块，保证最终地形完全由本次生成决定
        tilemap.ClearAllTiles();

        int x = 0;
        int surfaceY = 0;
        bool generatingGround = true;

        while (x < levelLength)
        {
            if (generatingGround)
            {
                int width = rng.Next(minPlatformWidth, maxPlatformWidth + 1);
                FillGround(x, width, surfaceY);
                x += width;

                // 每段最多 ±1 格摆动，并钳制在起点附近，防止随机游走越漂越远
                surfaceY = Mathf.Clamp(surfaceY + rng.Next(-1, 2), -maxHeightOffset, maxHeightOffset);
            }
            else
            {
                x += rng.Next(minGapWidth, gapCap + 1);
            }
            generatingGround = !generatingGround;
        }
    }

    void FillGround(int startX, int width, int surfaceY)
    {
        for (int x = startX; x < startX + width; x++)
        {
            for (int y = surfaceY; y > surfaceY - fillDepth; y--)
            {
                tilemap.SetTile(new Vector3Int(x, y, 0), groundTile);
            }
        }
    }
}
