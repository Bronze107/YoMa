using System;
using UnityEngine;

// 俯视角跟随：X/Y 都跟。不复用平台跳跃的 CameraFollow——那个只跟 X、
// Y 锁死防镜头钻地，横板专用
public class CameraFollowTopDown : MonoBehaviour
{
    public Transform target;
    public float smoothTime = 0.15f;

    // SmoothDamp 需要一个速度缓存，由本组件独占，不对外暴露
    Vector3 smoothVelocity;

    void Awake()
    {
        if (target == null)
        {
            throw new InvalidOperationException(
                "CameraFollowTopDown: " + name + " 未指定 target，请在 Inspector 里把玩家拖给 Target 字段");
        }
    }

    void LateUpdate()
    {
        Vector3 goal = new Vector3(target.position.x, target.position.y, transform.position.z);
        transform.position = Vector3.SmoothDamp(transform.position, goal, ref smoothVelocity, smoothTime);
    }
}
