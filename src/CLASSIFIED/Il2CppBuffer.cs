using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace CLASSIFIED
{
    /// <summary>
    /// A growable list of mesh data that is refilled again and again. It is filled in a C# array,
    /// where a write is just a write, and copied to the IL2CPP array the Mesh setters take in one
    /// go by <see cref="Upload"/>. Writing to the IL2CPP array directly costs a call into the game
    /// for every element (its indexer asks for the length each time), which was most of the
    /// terminal's cost during a load.
    /// </summary>
    internal sealed class Il2CppBuffer<T> where T : unmanaged
    {
        private T[] _items;
        private Il2CppStructArray<T> _array;

        public int Count { get; private set; }

        public Il2CppBuffer(int capacity)
        {
            _items = new T[Math.Max(4, capacity)];
        }

        public T this[int index] => _items[index];

        public void Clear() => Count = 0;

        public void Add(T value)
        {
            if (Count == _items.Length)
            {
                System.Array.Resize(ref _items, Count * 2);
            }
            _items[Count++] = value;
        }

        /// <summary>
        /// The contents as an IL2CPP array, reused from one call to the next. It is the size of the
        /// first contents exactly, since most drawings are made once, and doubles after that: the
        /// Mesh setters upload the whole of it. Past <see cref="Count"/> it holds leftovers, which
        /// no triangle may use. Buffers with the same count at every upload stay the same length.
        /// </summary>
        public Il2CppStructArray<T> Upload()
        {
            int length = _array == null ? 0 : _array.Length;
            if (_array == null || length < Count)
            {
                _array = new Il2CppStructArray<T>(Math.Max(4, Math.Max(Count, length * 2)));
            }
            _items.AsSpan(0, Count).CopyTo(_array.AsSpan());
            return _array;
        }
    }
}
