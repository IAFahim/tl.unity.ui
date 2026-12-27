using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Properties;
using UnityEngine;

namespace TlUi
{
    [DefaultExecutionOrder(TlUiOrder.Data)]
    public abstract class TlUiData<T> : MonoBehaviour, ITlUiDataSource where T : unmanaged, IComponentData
    {
        readonly TlUiValue<T> _shown = new TlUiValue<T>();
        T _fromGame;
        readonly PropertyPath _pathToData = new PropertyPath(nameof(TlUiValue<T>.Value));
        World _boundWorld;
        EntityQuery _singletonQuery;
        bool _hasQuery;
        bool _awake;
        bool _anythingShown;

        public object Source => _shown;

        public PropertyPath PathToData => _pathToData;

        public T Shown => _shown.Value;

        public long Version => _shown.Version;

        public World BoundWorld => _boundWorld;

        public void Bind(World world)
        {
            _anythingShown = false;
            if (_boundWorld == world)
                return;
            DisposeQuery();
            _boundWorld = world;
            EnsureQuery();
        }

        void EnsureQuery()
        {
            if (!_awake || _hasQuery || _boundWorld == null || !_boundWorld.IsCreated)
                return;
            _singletonQuery = _boundWorld.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<T>());
            _hasQuery = true;
        }

        void DisposeQuery()
        {
            if (_hasQuery && _boundWorld != null && _boundWorld.IsCreated)
                _singletonQuery.Dispose();
            _singletonQuery = default;
            _hasQuery = false;
        }

        protected virtual void OnDestroy() => DisposeQuery();

        bool BoundWorldIsUsable()
        {
            if (_boundWorld != null && _boundWorld.IsCreated)
                return _hasQuery;
            var defaultWorld = World.DefaultGameObjectInjectionWorld;
            if (defaultWorld == null || !defaultWorld.IsCreated)
                return false;
            Bind(defaultWorld);
            return _hasQuery;
        }

        static unsafe bool SameBytes(T first, T second) => UnsafeUtility.MemCmp(&first, &second, UnsafeUtility.SizeOf<T>()) == 0;

        protected virtual void Awake() => Initialize();

        void Initialize()
        {
            PropertyBag.Register(new TlUiValuePropertyBag<T>());
            _awake = true;
            EnsureQuery();
        }

        protected virtual void Update()
        {
            if (!_awake)
            {
                if (!gameObject.activeInHierarchy)
                    return;
                Initialize();
            }
            if (!BoundWorldIsUsable() || _singletonQuery.IsEmptyIgnoreFilter)
                return;
            _singletonQuery.CompleteDependency();
            if (_anythingShown && !SameBytes(_shown.Value, _fromGame))
            {
                var merged = UiFields<T>.TakeChangedFields(_singletonQuery.GetSingleton<T>(), _shown.Value, _fromGame);
                _singletonQuery.SetSingleton(merged);
                _shown.Value = merged;
                _fromGame = merged;
                _shown.Version++;
                return;
            }
            var latest = _singletonQuery.GetSingleton<T>();
            if (_anythingShown && SameBytes(latest, _shown.Value))
                return;
            _shown.Value = latest;
            _fromGame = latest;
            _shown.Version++;
            _anythingShown = true;
        }
    }
}
