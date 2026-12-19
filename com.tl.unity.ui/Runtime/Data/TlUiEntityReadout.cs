using System.Collections.Generic;
using Tl.Ui;
using Unity.Collections;
using Unity.Entities;
using Unity.Properties;
using UnityEngine;
using UnityEngine.UIElements;

namespace TlUi
{
    [DefaultExecutionOrder(TlUiOrder.Data)]
    public abstract class TlUiEntityReadout<TShown> : MonoBehaviour, ITlUiDataSource, ITlUiReadOnlySource where TShown : unmanaged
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
            _boundWorld = world;
            _query = world.EntityManager.CreateEntityQuery(ShownFrom);
            _anythingShown = false;
        }

        bool Shows(EntityManager manager, Entity entity) => entity != Entity.Null && manager.Exists(entity) && manager.HasComponent(entity, ShownFrom);

        Entity FirstFound()
        {
            if (_query.IsEmptyIgnoreFilter)
                return Entity.Null;
            using var found = _query.ToEntityArray(Allocator.Temp);
            return found.Length > 0 ? found[0] : Entity.Null;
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
            PropertyBag.Register(new TlUiEntityValuePropertyBag<TShown>());
        }

        protected virtual void Update()
        {
            AttachToContainer();
            if (!BoundWorldIsUsable())
                return;
            var manager = _boundWorld.EntityManager;
            _query.CompleteDependency();
            if (FindsItsOwnTarget && !Shows(manager, _target))
                Target = FirstFound();
            var has = Shows(manager, _target);
            var latest = has ? Read(manager, _target) : default;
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
