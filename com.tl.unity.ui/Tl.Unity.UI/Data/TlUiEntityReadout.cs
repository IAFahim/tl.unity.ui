using System.Collections.Generic;
using Tl.Ui;
using Unity.Collections;
using Unity.Entities;
using Unity.Properties;
using UnityEngine;
using UnityEngine.UIElements;

namespace TlUi
{
    internal interface ITlUiReadoutSource
    {
        void FollowPanel(TlUiPanel panel);
    }

    [DefaultExecutionOrder(TlUiOrder.Data)]
    public abstract class TlUiEntityReadout<TShown> : MonoBehaviour, ITlUiDataSource, ITlUiReadOnlySource, ITlUiReadoutSource
        where TShown : unmanaged
    {
        [Tooltip("Leave empty to use this as a panel's Data Source. Set it, with a Container Id, to show this entity's values inside one element of that panel, so one panel can show several entities (the player, the hand, the backpack).")]
        public TlUiPanel Panel;

        [Tooltip("The target Id of the element whose children bind to this entity's values by name.")]
        [Range(0, UiIds.HighestId)]
        public int ContainerId;

        readonly TlUiEntityValue<TShown> _shown = new TlUiEntityValue<TShown>();
        readonly PropertyPath _pathToData = new PropertyPath(nameof(TlUiEntityValue<TShown>.Value));
        readonly List<BindingInfo> _bindings = new List<BindingInfo>();
        Entity _target;
        bool _autoPicked;
        World _explicitWorld;
        World _boundWorld;
        EntityQuery _query;
        [System.NonSerialized] bool _hasQuery;
        [System.NonSerialized] bool _awake;
        TlUiPanel _sourcePanel;
        VisualElement _container;
        bool _anythingShown;
        bool _hasValue;

        public Entity Target
        {
            get => _target;
            set
            {
                if (_target == value && !_autoPicked)
                    return;
                _target = value;
                _autoPicked = false;
                _anythingShown = false;
            }
        }

        protected abstract ComponentType ShownFrom { get; }

        protected virtual bool FindsItsOwnTarget => false;

        protected abstract TShown Read(EntityManager manager, Entity entity);

        public object Source => _shown;

        public PropertyPath PathToData => _pathToData;

        public TShown Shown => _shown.Value;

        public bool HasValue => _hasValue;

        public long Version => _shown.Version;

        public World BoundWorld => _boundWorld;

        public VisualElement Container => _container;

        public string SourceName => GetType().Name + " on " + name;

        public void Bind(World world)
        {
            _explicitWorld = world;
            ChangeWorld(world);
            EnsureQuery();
        }

        void ITlUiReadoutSource.FollowPanel(TlUiPanel panel) => _sourcePanel = panel;

        void ChangeWorld(World world)
        {
            if (_boundWorld == world)
                return;
            DisposeQuery();
            if (_boundWorld != null)
                Target = Entity.Null;
            _boundWorld = world;
            _anythingShown = false;
        }

        bool EnsureQuery()
        {
            if (_hasQuery)
                return true;
            if (!_awake || _boundWorld == null || !_boundWorld.IsCreated)
                return false;
            _query = _boundWorld.EntityManager.CreateEntityQuery(ShownFrom);
            _hasQuery = true;
            return true;
        }

        void DisposeQuery()
        {
            if (_hasQuery && _boundWorld != null && _boundWorld.IsCreated)
                _query.Dispose();
            _query = default;
            _hasQuery = false;
        }

        bool Shows(EntityManager manager, Entity entity) => entity != Entity.Null && manager.Exists(entity) && manager.HasComponent(entity, ShownFrom);

        Entity FirstFound()
        {
            var count = _query.CalculateEntityCount();
            if (count == 0)
                return Entity.Null;
            if (count == 1 && !ShownFrom.TypeIndex.IsEnableable)
                return _query.GetSingletonEntity();
            using var found = _query.ToEntityArray(Allocator.Temp);
            return found[0];
        }

        protected virtual void Awake() => Initialize();

        void Initialize()
        {
            PropertyBag.Register(new TlUiEntityValuePropertyBag<TShown>());
            _awake = true;
            EnsureQuery();
        }

        protected virtual void OnDestroy() => DisposeQuery();

        protected virtual void Update()
        {
            if (!_awake)
            {
                if (!didAwake || !gameObject.activeInHierarchy)
                    return;
                Initialize();
            }
            AttachToContainer();
            var panelWorld = Panel != null ? Panel.BoundWorld : _sourcePanel != null ? _sourcePanel.BoundWorld : null;
            ChangeWorld(_explicitWorld ?? panelWorld ?? World.DefaultGameObjectInjectionWorld);
            if (_boundWorld == null || !_boundWorld.IsCreated)
            {
                if (_boundWorld != null)
                    Target = Entity.Null;
                Publish(false, default);
                return;
            }
            if (!EnsureQuery())
                return;
            var manager = _boundWorld.EntityManager;
            _query.CompleteDependency();
            var findsTarget = FindsItsOwnTarget;
            if (!findsTarget && _autoPicked)
                Target = Entity.Null;
            var has = Shows(manager, _target);
            if (!has && findsTarget)
            {
                Target = FirstFound();
                has = _autoPicked = _target != Entity.Null;
            }
            Publish(has, has ? Read(manager, _target) : default);
        }

        void Publish(bool has, TShown latest)
        {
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
}
