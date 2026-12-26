using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Playables;

namespace TlUi
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayableDirector))]
    [AddComponentMenu("Tl UI/Tl UI Timelines")]
    [HelpURL("https://github.com/IAFahim/tl.unity.ui/tree/main/com.tl.unity.ui")]
    public sealed class TlUiTimelines : MonoBehaviour
    {
        public const int MostTargetNames = 64;

        internal const string TargetNameTooLong = "This element name is too long for a Tl UI target. Shorten its Name in UI Builder to 61 UTF-8 bytes or fewer.";

        internal static bool TargetNameFits(string name) => name == null || Encoding.UTF8.GetByteCount(name) <= 61;

        [Tooltip("Element names from your UXML that clips can target on panels linked to this Screen Timelines. Right-click a UI clip and pick Tl UI Target to add names. Keep each name at its assigned position because clips store that position.")]
        public List<string> TargetNames = new List<string>();
    }
}
