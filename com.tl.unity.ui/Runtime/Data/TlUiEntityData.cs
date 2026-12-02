using System.Collections.Generic;
using Tl.Ui;
using Unity.Entities;
using Unity.Properties;
using UnityEngine;
using UnityEngine.UIElements;

namespace TlUi
{
    [DefaultExecutionOrder(TlUiOrder.Data)]
    public abstract class TlUiEntityData<T> : MonoBehaviour, ITlUiDataSource, ITlUiReadOnlySource where T : unmanaged, IComponentData
    {
        [Tooltip("Leave empty to use this as a panel's Data Source. Set it, with a Container Id, to show this entity's values inside one element of that panel, so one panel can show several entities (the player, the hand, the backpack).")]
        public TlUiPanel Panel;

        [Tooltip("The target Id of the element whose children bind to this entity's values by name.")]
        [Range(0, UiIds.HighestId)]
        public int ContainerId;

        readonly TlUiEntityValue<T> _shown = new TlUiEntityValue<T>();
        readonly PropertyPath _pathToData = new PropertyPath(nameof(TlUiEntityValue<T>.Value));
        readonly List<BindingInfo> _bindings = new List<BindingInfo>();
        Entity _target;
        World _boundWorld;
        EntityQuery _query;
        VisualElement _container;
        bool _anythingShown;
        bool _hasValue;

        public Entity Target
        {
            get => _target;
            set
            {
                if (_target == value)
                    return;
                _target = value;
                _anythingShown = false;
            }
        }

        public object Source => _shown;

        public PropertyPath PathToData => _pathToData;

        public T Shown => _shown.Value;

        public bool HasValue => _hasValue;

        public long Version => _shown.Version;

        public World BoundWorld => _boundWorld;

        public VisualElement Container => _container;

        public string SourceName => GetType().Name + " on " + name;

        public void Bind(World world)
        {
            _boundWorld = world;
            _query = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<T>());
            _anythingShown = false;
        }

        bool BoundWorldIsUsable()
        {
            if (_boundWorld != null && _boundWorld.IsCreated)
                return true;
            var defaultWorld = World.DefaultGameObjectInjectionWorld;
            if (defaultWorld == null || !defaultWorld.IsCreated)
                return false;
            Bind(defaultWorld);
            return true;
        }

        protected virtual void Awake()
        {
            PropertyBag.Register(new TlUiEntityValuePropertyBag<T>());
        }

        protected virtual void Update()
        {
            AttachToContainer();
            if (!BoundWorldIsUsable())
                return;
            var manager = _boundWorld.EntityManager;
            _query.CompleteDependency();
            var has = _target != Entity.Null && manager.Exists(_target) && manager.HasComponent<T>(_target);
            var latest = has ? manager.GetComponentData<T>(_target) : default;
            if (_anythingShown && has == _hasValue && UiRowChanges.SameBytes(latest, _shown.Value))
                return;
            _shown.Value = latest;
            _hasValue = has;
            _shown.Version++;
            _anythingShown = true;
        }

        void AttachToContainer()
        {
            if (Panel == null)
                return;
            var container = Panel.FirstElementOf(ContainerId);
            if (container == _container)
                return;
            _container = container;
            if (container == null)
                return;
            container.dataSource = _shown;
            container.dataSourcePath = _pathToData;
            TlUiWriteBack.Warn(container, _bindings, SourceName, this);
        }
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
