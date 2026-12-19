using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace TlUi
{
    public abstract class TlUiEntityData<T> : TlUiEntityReadout<T> where T : unmanaged, IComponentData
    {
        protected override ComponentType ShownFrom => ComponentType.ReadOnly<T>();

        protected override T Read(EntityManager manager, Entity entity) => manager.GetComponentData<T>(entity);
    }

    public interface ITlUiReadOnlySource
    {
        string SourceName { get; }
    }

    public static class TlUiWriteBack
    {
        public static string FirstWrite(VisualElement root, List<BindingInfo> scratch)
        {
            if (root == null)
                return null;
            scratch.Clear();
            root.GetBindingInfos(scratch);
            foreach (var info in scratch)
                if (info.binding is DataBinding data && (data.bindingMode == BindingMode.TwoWay || data.bindingMode == BindingMode.ToSource))
                    return (string.IsNullOrEmpty(root.name) ? root.GetType().Name : root.name) + "." + info.bindingId;
            for (var child = 0; child < root.hierarchy.childCount; child++)
            {
                var element = root.hierarchy[child];
                if (element.dataSource != null)
                    continue;
                var found = FirstWrite(element, scratch);
                if (found != null)
                    return found;
            }
            return null;
        }

        public static bool Warn(VisualElement root, List<BindingInfo> scratch, string source, Object context)
        {
            var found = FirstWrite(root, scratch);
            if (found == null)
                return false;
            Debug.LogWarning("Tl UI: " + found + " binds TwoWay or ToSource to " + source + ", which only shows game values. The UI does not write them back; send a command to the game instead, and set the binding to ToTarget.", context);
            return true;
        }
    }
}
