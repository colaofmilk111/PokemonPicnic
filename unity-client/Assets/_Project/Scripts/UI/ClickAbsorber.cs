using UnityEngine;
using UnityEngine.EventSystems;

namespace PokemonPicnic.UI
{
    /// <summary>纯点击吸收：实现 IPointerClickHandler 但什么都不做。
    /// 阻止事件冒泡到父级 Button，不影响子级 Button 的交互。</summary>
    public class ClickAbsorber : MonoBehaviour, IPointerClickHandler
    {
        public void OnPointerClick(PointerEventData eventData) { /* 吞掉，不冒泡 */ }
    }
}
