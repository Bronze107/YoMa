using System;

// 一波刷怪：从 startTime 秒起，每 spawnInterval 秒刷 spawnCount 只。
// EnemySpawner 要求数组按 startTime 升序；同一时刻只按最后一个满足
// startTime <= 经过秒数 的波执行
[Serializable]
public class WaveConfig
{
    public float startTime;
    public float spawnInterval;
    public int spawnCount;
}
