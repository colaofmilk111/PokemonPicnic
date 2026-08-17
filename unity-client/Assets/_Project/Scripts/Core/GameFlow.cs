using UnityEngine;

namespace PokemonPicnic.Core
{
    /// <summary>
    /// 全局游戏流程状态机。P0：Auth(未登录) ↔ InGame(已登录)。
    /// 控制 authRoot（登录界面）与 gameRoot（游戏主界面）的显隐，确保「未登录看不到游戏内容」。
    /// 后续阶段在此扩展子状态（休息期 / 营业期 等）。
    /// </summary>
    public class GameFlow : Singleton<GameFlow>
    {
        public enum Phase { Auth, InGame }

        [Tooltip("登录/注册界面根对象（AuthUI 所在对象）")]
        [SerializeField] private GameObject authRoot;

        [Tooltip("游戏主界面根对象（未登录时隐藏；登录后显示）")]
        [SerializeField] private GameObject gameRoot;

        [Tooltip("世界空间玩法根对象（未登录时与游戏主界面一起隐藏）")]
        [SerializeField] private GameObject gameWorldRoot;

        public Phase Current { get; private set; } = Phase.Auth;
        public GameObject GameWorldRoot => gameWorldRoot;

        /// <summary>登录/注册成功后调用：进入游戏。</summary>
        public void EnterGame() => SetPhase(Phase.InGame);

        /// <summary>退出登录后调用：回到登录界面。</summary>
        public void ExitToAuth() => SetPhase(Phase.Auth);

        private void SetPhase(Phase p)
        {
            Current = p;
            // 未登录：只显示登录界面、隐藏游戏内容；登录后反之。
            if (authRoot != null) authRoot.SetActive(p == Phase.Auth);
            if (gameRoot != null) gameRoot.SetActive(p == Phase.InGame);
            if (gameWorldRoot != null) gameWorldRoot.SetActive(p == Phase.InGame);
            Debug.Log($"[GameFlow] 阶段切换 → {p}");
        }

        private void Start()
        {
            // 默认从登录界面开始。若本地有有效 token，AuthUI 会自动登录并调用 EnterGame。
            SetPhase(Phase.Auth);
        }
    }
}
