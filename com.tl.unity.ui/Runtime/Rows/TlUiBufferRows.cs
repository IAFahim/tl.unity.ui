using System.Collections;
using System.Collections.Generic;
using Tl.Ui;
using Unity.Collections;
using Unity.Entities;
using Unity.Properties;
using UnityEngine;

namespace TlUi
{
    [DefaultExecutionOrder(TlUiOrder.Data)]
    public abstract class TlUiBufferRows<T> : MonoBehaviour, ITlUiRows where T : unmanaged, IBufferElementData
    {
        readonly List<TlUiValue<T>> _rows = new List<TlUiValue<T>>();
        readonly PropertyPath _pathToRow = new PropertyPath(nameof(TlUiValue<T>.Value));
        World _boundWorld;
        EntityQuery _ownerQuery;
        bool _hasQuery;
        bool _awake;
        long _countVersion;

        Entity _target;
        bool _explicitTarget;

        public Entity Target
        {
            get => _target;
            set
            {
                _target = value;
                _explicitTarget = value != Entity.Null;
            }
        }

        public IList Items => _rows;

        public PropertyPath PathToRow => _pathToRow;

        public long CountVersion => _countVersion;

        public World BoundWorld => _boundWorld;

        public void Bind(World world)
        {
            if (_boundWorld == world)
                return;
            if (_boundWorld != null)
            {
                _target = Entity.Null;
                ClearRows();
            }
            DisposeQuery();
            _boundWorld = world;
            EnsureQuery();
        }

        void EnsureQuery()
        {
            if (!_awake || _hasQuery || _boundWorld == null || !_boundWorld.IsCreated)
                return;
            _ownerQuery = _boundWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<T>());
            _hasQuery = true;
        }

        void DisposeQuery()
        {
            if (_hasQuery && _boundWorld != null && _boundWorld.IsCreated)
                _ownerQuery.Dispose();
            _ownerQuery = default;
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

        protected virtual void Awake() => Initialize();

        void Initialize()
        {
            PropertyBag.Register(new TlUiValuePropertyBag<T>());
            _awake = true;
            EnsureQuery();
        }

        void ClearRows()
        {
            if (_rows.Count == 0)
                return;
            _rows.Clear();
            _countVersion++;
        }

        protected virtual void Update()
        {
            if (!_awake)
            {
                if (!gameObject.activeInHierarchy)
                    return;
                Initialize();
            }
            if (!BoundWorldIsUsable())
            {
                _target = Entity.Null;
                ClearRows();
                return;
            }
            var manager = _boundWorld.EntityManager;
            _ownerQuery.CompleteDependency();
            var owner = Target;
            if (!_explicitTarget && !_ownerQuery.IsEmpty)
            {
                using var owners = _ownerQuery.ToEntityArray(Allocator.Temp);
                owner = owners[0];
            }
            var has = owner != Entity.Null && manager.Exists(owner) && manager.HasBuffer<T>(owner);
            var buffer = has ? manager.GetBuffer<T>(owner, true) : default;
            var length = has ? buffer.Length : 0;
            if (length != _rows.Count)
            {
                while (_rows.Count < length)
                    _rows.Add(new TlUiValue<T>());
                if (_rows.Count > length)
                    _rows.RemoveRange(length, _rows.Count - length);
                _countVersion++;
            }
            for (var row = 0; row < length; row++)
            {
                var latest = buffer[row];
                var shown = _rows[row];
                if (UiRowChanges.SameBytes(latest, shown.Value))
                    continue;
                shown.Value = latest;
                shown.Version++;
            }
        }
    }
}
