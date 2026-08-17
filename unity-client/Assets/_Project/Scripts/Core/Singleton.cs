using UnityEngine;

namespace PokemonPicnic.Core
{
    /// <summary>轻量单例基类：场景中持久化第一个实例，重复实例自毁。</summary>
    public abstract class Singleton<T> : MonoBehaviour where T : MonoBehaviour
    {
        private static T _instance;
        private static bool _appIsQuitting;

        public static T Instance
        {
            get
            {
                if (_appIsQuitting) return null;
                if (_instance == null)
                {
                    _instance = FindObjectOfType<T>();
                    if (_instance == null)
                    {
                        var go = new GameObject(typeof(T).Name);
                        _instance = go.AddComponent<T>();
                    }
                }
                return _instance;
            }
        }

        protected virtual void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this as T;
        }

        protected virtual void OnApplicationQuit() => _appIsQuitting = true;
    }
}
