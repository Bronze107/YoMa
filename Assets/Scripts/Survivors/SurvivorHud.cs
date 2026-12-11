using System;
using UnityEngine;

// 原型界面全在 OnGUI 画，不搭 UGUI：血条、经验条、计时、升级三选一、死亡结算。
// 升级/死亡期间 SurvivorPlayer 把 timeScale 冻在 0，IMGUI 的按钮点击不受时钟影响
public class SurvivorHud : MonoBehaviour
{
    public SurvivorPlayer player;

    GUIStyle textStyle;
    GUIStyle buttonStyle;

    void Awake()
    {
        if (player == null)
        {
            throw new InvalidOperationException(
                "SurvivorHud: " + name + " 未指定 player，请在 Inspector 里把玩家拖给 Player 字段");
        }
    }

    void OnGUI()
    {
        // GUIStyle 依赖 GUI.skin，只能在 OnGUI 里建；建好就缓存，避免每帧重建
        if (textStyle == null)
        {
            textStyle = new GUIStyle(GUI.skin.label);
            textStyle.fontSize = 16;
            textStyle.normal.textColor = Color.white;
            buttonStyle = new GUIStyle(GUI.skin.button);
            buttonStyle.fontSize = 16;
            buttonStyle.wordWrap = true;
        }

        DrawStatus();
        if (player.pendingUpgrades != null)
        {
            DrawUpgradeChoices();
        }
        else if (player.dead)
        {
            DrawGameOver();
        }
    }

    void DrawStatus()
    {
        DrawBar(new Rect(20f, 20f, 220f, 22f), player.health / player.maxHealth, Color.red);
        DrawBar(new Rect(20f, 48f, 220f, 14f), player.xp / player.xpToNext, Color.cyan);
        string text = "等级 " + player.level + "    击杀 " + player.killCount
            + "    时间 " + FormatTime(Time.timeSinceLevelLoad);
        GUI.Label(new Rect(20f, 68f, 400f, 24f), text, textStyle);
    }

    void DrawBar(Rect rect, float fill, Color color)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = color;
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fill), rect.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void DrawUpgradeChoices()
    {
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float panelWidth = 640f;
        float left = (Screen.width - panelWidth) * 0.5f;
        GUI.Label(new Rect(left, Screen.height * 0.25f, panelWidth, 30f), "升级！三选一", textStyle);

        UpgradeOption[] choices = player.pendingUpgrades;
        for (int i = 0; i < choices.Length; i++)
        {
            Rect buttonRect = new Rect(left, Screen.height * 0.25f + 40f + i * 70f, panelWidth, 60f);
            if (GUI.Button(buttonRect, choices[i].title + "\n" + choices[i].description, buttonStyle))
            {
                // 选择会换掉整个待选数组，点击后立刻停画这一帧，免得拿旧数组继续渲染
                player.ChooseUpgrade(i);
                return;
            }
        }
    }

    void DrawGameOver()
    {
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float panelWidth = 480f;
        float left = (Screen.width - panelWidth) * 0.5f;
        float top = Screen.height * 0.35f;
        GUI.Label(new Rect(left, top, panelWidth, 36f), "你死了", textStyle);
        GUI.Label(new Rect(left, top + 44f, panelWidth, 30f),
            "存活 " + FormatTime(Time.timeSinceLevelLoad)
            + "    等级 " + player.level
            + "    击杀 " + player.killCount,
            textStyle);
        GUI.Label(new Rect(left, top + 88f, panelWidth, 30f), "按 R 重新开始", textStyle);
    }

    static string FormatTime(float seconds)
    {
        int total = Mathf.FloorToInt(seconds);
        return (total / 60).ToString("D2") + ":" + (total % 60).ToString("D2");
    }
}
