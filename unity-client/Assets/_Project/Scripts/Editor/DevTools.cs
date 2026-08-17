using PokemonPicnic.Online;
using UnityEditor;
using UnityEngine;

namespace PokemonPicnic.Editor
{
    /// <summary>
    /// 开发期小工具：清理本地登录存档（PlayerPrefs 中的 token）等。
    /// Unity 运行时把登录 token 存在 PlayerPrefs（键名 pp_jwt），
    /// 下次 Play 会自动登录；用这里的菜单可清除。
    /// </summary>
    public static class DevTools
    {
        [MenuItem("PokemonPicnic/Clear Saved Login (PlayerPrefs)")]
        public static void ClearSavedLogin()
        {
            PlayerPrefs.DeleteKey(ApiClient.PrefKeyToken);
            PlayerPrefs.DeleteKey(ApiClient.PrefKeyAccountToken);
            PlayerPrefs.Save();
            Debug.Log($"[DevTools] 已清除账号与存档登录 token。下次 Play 将回到登录页。");
        }

        [MenuItem("PokemonPicnic/Clear ALL PlayerPrefs")]
        public static void ClearAllPlayerPrefs()
        {
            if (!EditorUtility.DisplayDialog(
                    "清除全部 PlayerPrefs",
                    "将删除本项目所有 PlayerPrefs（含登录 token 及其他缓存的设置），确定？",
                    "清除", "取消"))
                return;
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
            Debug.Log("[DevTools] 已清除全部 PlayerPrefs。");
        }
    }
}
