using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace TlUi
{
    public static class UiFields<T> where T : unmanaged
    {
        const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly (int Offset, int Size)[] s_Leaves;

        static UiFields()
        {
            var fields = typeof(T).GetFields(InstanceFields);
            Count = fields.Length;
            var leaves = new List<(int Offset, int Size)>(Count);
            foreach (var field in fields)
                AddLeaves(field, 0, leaves);
            s_Leaves = leaves.ToArray();
        }

        public static int Count { get; }

        static bool HasInlineArrayStorage(Type type)
        {
            foreach (var attribute in type.CustomAttributes)
                if (attribute.AttributeType.FullName == "System.Runtime.CompilerServices.InlineArrayAttribute")
                    return true;
            return false;
        }

        static void AddLeaves(FieldInfo field, int parentOffset, List<(int Offset, int Size)> leaves)
        {
            var type = field.FieldType;
            var offset = parentOffset + UnsafeUtility.GetFieldOffset(field);
            if (type.IsValueType && !type.IsEnum && type.Assembly != typeof(int).Assembly && !type.IsExplicitLayout &&
                !typeof(IUTF8Bytes).IsAssignableFrom(type) && !field.IsDefined(typeof(FixedBufferAttribute), false) && !HasInlineArrayStorage(type))
            {
                var fields = type.GetFields(InstanceFields);
                if (fields.Length != 0)
                {
                    foreach (var nested in fields)
                        AddLeaves(nested, offset, leaves);
                    return;
                }
            }
            leaves.Add((offset, UnsafeUtility.SizeOf(type)));
        }

        public static unsafe T TakeChangedFields(T into, T changed, T before)
        {
            var target = (byte*)&into;
            var after = (byte*)&changed;
            var previous = (byte*)&before;
            foreach (var (offset, size) in s_Leaves)
                if (UnsafeUtility.MemCmp(after + offset, previous + offset, size) != 0)
                    UnsafeUtility.MemCpy(target + offset, after + offset, size);
            return into;
        }
    }
}
