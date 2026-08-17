using System.Collections;
using System.Threading.Tasks;
using PokemonPicnic.Core;
using UnityEngine;
using UnityEngine.Events;

namespace PokemonPicnic.Online
{
    /// <summary>
    /// 排行榜服务。默认用 REST 轮询。
    /// 实时模式（可选）：在 WebGL 下通过 .jslib 插件桥接浏览器 EventSource 订阅 /leaderboard/stream。
    /// 见 docs/api-contract.md 的 SSE 说明。
    /// </summary>
    public class LeaderboardService : Singleton<LeaderboardService>
    {
        [Tooltip("排行榜刷新时触发")]
        public UnityEvent<LeaderboardRow[]> onUpdated = new();

        [SerializeField] private string metric = "coins";
        [SerializeField] private float pollIntervalSeconds = 10f;
        [SerializeField] private bool autoPoll = true;

        private Coroutine _pollRoutine;

        private void Start()
        {
            if (autoPoll) StartPolling();
        }

        public void StartPolling()
        {
            if (_pollRoutine != null) return;
            _pollRoutine = StartCoroutine(PollLoop());
        }

        public void StopPolling()
        {
            if (_pollRoutine != null) StopCoroutine(_pollRoutine);
            _pollRoutine = null;
        }

        private IEnumerator PollLoop()
        {
            var wait = new WaitForSeconds(pollIntervalSeconds);
            while (true)
            {
                yield return FetchOnce();
                yield return wait;
            }
        }

        public async Task FetchOnce()
        {
            var rows = await ApiClient.Instance.GetLeaderboardAsync(metric);
            onUpdated?.Invoke(rows ?? System.Array.Empty<LeaderboardRow>());
        }
    }
}
