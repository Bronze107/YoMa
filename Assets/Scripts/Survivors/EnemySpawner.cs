using System;
using System.Collections.Generic;
using UnityEngine;

// 刷怪器：按 WaveConfig[] 的时间线在玩家四周的圆环上出怪。
// 敌人列表由本组件独占，AutoWeapon 找目标也从这里查
public class EnemySpawner : MonoBehaviour
{
    [Header("引用")]
    public SurvivorPlayer player;
    public Enemy enemyPrefab;

    [Header("刷怪")]
    public WaveConfig[] waves;
    // 出怪环半径：必须大于相机视野半径，否则怪直接刷在画面里
    public float spawnRadius = 12f;
    public int maxEnemies = 200;

    List<Enemy> liveEnemies = new List<Enemy>();
    int activeWaveIndex = -1;
    float nextSpawnTime;

    void Awake()
    {
        if (player == null || enemyPrefab == null)
        {
            throw new InvalidOperationException(
                "EnemySpawner: " + name + " 缺少引用，请把玩家和敌人 prefab 都拖进 Inspector");
        }
        if (waves == null || waves.Length == 0)
        {
            throw new InvalidOperationException(
                "EnemySpawner: " + name + " 至少要配置一个 WaveConfig");
        }
        for (int i = 0; i < waves.Length; i++)
        {
            WaveConfig wave = waves[i];
            if (wave == null || wave.startTime < 0f || wave.spawnInterval <= 0f || wave.spawnCount < 1)
            {
                throw new InvalidOperationException(
                    "EnemySpawner: waves[" + i + "] 非法：startTime >= 0、spawnInterval > 0、spawnCount >= 1（当前 "
                    + ((wave == null) ? "null" : wave.startTime + " / " + wave.spawnInterval + " / " + wave.spawnCount) + "）");
            }
            // 同一时刻只按最后一个满足 startTime <= 经过秒数 的波执行，
            // 乱序的话排在前面的波会被静默跳过，这里直接报错
            if (i > 0 && wave.startTime < waves[i - 1].startTime)
            {
                throw new InvalidOperationException(
                    "EnemySpawner: waves[" + i + "].startTime = " + wave.startTime
                    + " 小于前一波 " + waves[i - 1].startTime + "，数组必须按 startTime 升序");
            }
        }
        if (spawnRadius <= 0f || maxEnemies < 1)
        {
            throw new InvalidOperationException(
                "EnemySpawner: " + name + " 需要 spawnRadius > 0（当前 " + spawnRadius + "）、maxEnemies >= 1（当前 " + maxEnemies + "）");
        }
        if (enemyPrefab.moveSpeed >= player.moveSpeed)
        {
            throw new InvalidOperationException(
                "EnemySpawner: 敌人 moveSpeed = " + enemyPrefab.moveSpeed + " >= 玩家 moveSpeed = "
                + player.moveSpeed + "，玩家永远甩不掉追兵");
        }
    }

    void Update()
    {
        // 全局时钟停着（开局选武器、升级三选一、死亡）就不出怪：
        // 开局暂停正好卡在第 0 秒、第一波 startTime 也是 0，不拦会当场刷出第一波冻在场上
        if (Time.timeScale == 0f)
        {
            return;
        }
        float elapsed = Time.timeSinceLevelLoad;
        int waveIndex = FindActiveWaveIndex(elapsed);
        if (waveIndex < 0)
        {
            return;
        }
        if (waveIndex != activeWaveIndex)
        {
            // 换波立即出第一批，不等旧波的下一拍
            activeWaveIndex = waveIndex;
            nextSpawnTime = elapsed;
        }
        if (elapsed < nextSpawnTime)
        {
            return;
        }
        nextSpawnTime = elapsed + waves[waveIndex].spawnInterval;
        SpawnWaveBurst(waves[waveIndex].spawnCount);
    }

    // 当前生效的波：startTime 最晚且 <= elapsed 的那个；一波都没开始返回 -1
    int FindActiveWaveIndex(float elapsed)
    {
        int result = -1;
        for (int i = 0; i < waves.Length; i++)
        {
            if (waves[i].startTime <= elapsed)
            {
                result = i;
            }
        }
        return result;
    }

    void SpawnWaveBurst(int count)
    {
        // 死亡的敌人是被 Destroy 的 fake-null，先清掉再数，否则会一直占着 maxEnemies 名额
        for (int i = liveEnemies.Count - 1; i >= 0; i--)
        {
            if (liveEnemies[i] == null)
            {
                liveEnemies.RemoveAt(i);
            }
        }
        for (int i = 0; i < count && liveEnemies.Count < maxEnemies; i++)
        {
            // 圆环上随机角度：出怪距离恒为 spawnRadius，都在相机视野外缘
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            Vector2 position = (Vector2)player.transform.position
                + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * spawnRadius;
            Enemy enemy = Instantiate(enemyPrefab, position, Quaternion.identity);
            enemy.player = player;
            liveEnemies.Add(enemy);
        }
    }

    // 给 AimedShot 找目标用；被销毁的条目跳过
    public Enemy FindNearestEnemy(Vector2 from)
    {
        Enemy nearest = null;
        float nearestSqrDistance = float.MaxValue;
        for (int i = 0; i < liveEnemies.Count; i++)
        {
            Enemy enemy = liveEnemies[i];
            if (enemy == null)
            {
                continue;
            }
            float sqrDistance = ((Vector2)enemy.transform.position - from).sqrMagnitude;
            if (sqrDistance < nearestSqrDistance)
            {
                nearestSqrDistance = sqrDistance;
                nearest = enemy;
            }
        }
        return nearest;
    }
}
