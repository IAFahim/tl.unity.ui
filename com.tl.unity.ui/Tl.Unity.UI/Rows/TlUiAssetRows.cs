using System.Collections;
using System.Collections.Generic;
using Unity.Properties;
using UnityEngine;

namespace TlUi
{
    [CreateAssetMenu(menuName = "Tl UI/Asset Rows", fileName = "Asset Rows")]
    public sealed class TlUiAssetRows : ScriptableObject, ITlUiRows
    {
        [Tooltip("The rows, in order. Each row element's data source is its asset, so bind the asset's [CreateProperty] fields in the row template.")]
        public List<ScriptableObject> Items = new List<ScriptableObject>();

        IList ITlUiRows.Items => Items;

        public PropertyPath PathToRow => default;

        public long CountVersion => Items.Count;
    }

    // Owned by each active panel list, not by the persistent ScriptableObject.
    // External List<T> mutations have no notification, so compare ordered reference identity.
    internal sealed class AssetRowsObservation<T> where T : class
    {
        readonly List<T> _shownItems = new List<T>();
        List<T> _shownSource;

        public bool Changed(List<T> items)
        {
            if (ReferenceEquals(_shownSource, items) && _shownItems.Count == items.Count)
            {
                var same = true;
                for (var index = 0; index < items.Count; index++)
                    if (!ReferenceEquals(_shownItems[index], items[index]))
                    {
                        same = false;
                        break;
                    }
                if (same)
                    return false;
            }
            _shownSource = items;
            _shownItems.Clear();
            _shownItems.AddRange(items);
            return true;
        }

        public void Clear()
        {
            _shownSource = null;
            _shownItems.Clear();
        }
    }
}
