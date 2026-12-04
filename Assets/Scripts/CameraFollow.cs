using System;
using UnityEngine;

public class CameraFollow : MonoBehaviour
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
                "CameraFollow: " + name + " 未指定 target，请在 Inspector 里把玩家拖给 Target 字段");
        }
    }

    void LateUpdate()
    {
        // 横板经典做法：只跟 X，Y 固定，避免镜头钻进地下
        Vector3 goal = new Vector3(target.position.x, transform.position.y, transform.position.z);
        transform.position = Vector3.SmoothDamp(transform.position, goal, ref smoothVelocity, smoothTime);
    }
}
