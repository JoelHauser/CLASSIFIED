using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace CLASSIFIED
{
    /// <summary>
    /// A growable list kept in an IL2CPP array, for mesh data rebuilt every frame. On IL2CPP the
    /// Mesh setters take Il2CppStructArray, and converting a C# List each frame would allocate a new
    /// IL2CPP array every time; this one is reused, written in place through its indexer (a direct
    /// memory write, no native call), and handed over with a start and length.
    /// </summary>
    internal sealed class Il2CppBuffer<T> where T : unmanaged
    {
        public Il2CppStructArray<T> Array { get; private set; }

        public int Count { get; private set; }

        public Il2CppBuffer(int capacity)
        {
            Array = new Il2CppStructArray<T>(Math.Max(4, capacity));
        }

        public T this[int index]
        {
            get => Array[index];
            set => Array[index] = value;
        }

        public void Clear() => Count = 0;

        public void Add(T value)
        {
            if (Count == Array.Length)
            {
                var bigger = new Il2CppStructArray<T>(Array.Length * 2);
                for (int i = 0; i < Count; i++)
                {
                    bigger[i] = Array[i];
                }
                Array = bigger;
            }
            Array[Count++] = value;
        }
    }
}
