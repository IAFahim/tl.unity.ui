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
        long _countVersion;

        public Entity Target { get; set; }

        public IList Items => _rows;

        public PropertyPath PathToRow => _pathToRow;

        public long CountVersion => _countVersion;

        public World BoundWorld => _boundWorld;

        public void Bind(World world)
        {
            if (_boundWorld == world)
                return;
            DisposeQuery();
            _boundWorld = world;
            _ownerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<T>());
        }

        void DisposeQuery()
        {
            if (_boundWorld != null && _boundWorld.IsCreated)
                _ownerQuery.Dispose();
            _ownerQuery = default;
        }

        protected virtual void OnDestroy() => DisposeQuery();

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
            PropertyBag.Register(new TlUiValuePropertyBag<T>());
        }

        protected virtual void Update()
        {
            if (!BoundWorldIsUsable())
                return;
            var manager = _boundWorld.EntityManager;
            _ownerQuery.CompleteDependency();
            var owner = Target;
            if (owner == Entity.Null && !_ownerQuery.IsEmpty)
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
