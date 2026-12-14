using System.Numerics;

namespace CodeLooper.Looper;

/// <summary>
/// One overdub pass that can be undone. Before a loop sample is modified for the first time during the
/// pass, its old value is saved here (copy-before-write), so allocating the layer is the only cost
/// paid outside the audio thread. Undo/redo just swaps the saved samples with the live ones.
/// </summary>
internal sealed class UndoLayer
{
    public readonly float[] Saved;
    private readonly ulong[] _mask;
    public int SavedCount;

    public UndoLayer(int length)
    {
        Saved = new float[length];
        _mask = new ulong[(length + 63) >> 6];
    }

    public int Length => Saved.Length;

    public void Reset()
    {
        Array.Clear(_mask);
        SavedCount = 0;
    }

    /// <summary>Remember buffer[index] unless it was already saved in this pass.</summary>
    public void SaveBefore(float[] buffer, int index)
    {
        if (SavedCount >= Saved.Length) return;
        ref ulong word = ref _mask[index >> 6];
        ulong bit = 1UL << (index & 63);
        if ((word & bit) != 0) return;
        word |= bit;
        Saved[index] = buffer[index];
        SavedCount++;
    }

    /// <summary>Swaps saved samples with the live buffer (undo and redo are the same operation).</summary>
    public void Swap(float[] buffer)
    {
        int n = Math.Min(buffer.Length, Saved.Length);
        for (int w = 0; w < _mask.Length; w++)
        {
            ulong word = _mask[w];
            while (word != 0)
            {
                int bitIndex = BitOperations.TrailingZeroCount(word);
                word &= word - 1;
                int i = (w << 6) + bitIndex;
                if (i >= n) break;
                (buffer[i], Saved[i]) = (Saved[i], buffer[i]);
            }
        }
    }
}
