using System;
using System.Linq;

namespace SSHy;

public enum FlipResult { Ignored, First, Hidden, Match, Miss }

// Pairs of random key glyphs, face down. Flip two; equal ones stay open.
public class MemoryGame
{
    public string[] Cards { get; }
    public bool[] Solved { get; }
    public int Moves { get; private set; }
    public bool Done => Solved.All(s => s);

    int? _open;
    public int? Open => _open; // the card waiting for its partner

    public MemoryGame(Random rng, int pairs = 8)
    {
        var faces = Enumerable.Range(0, pairs).Select(_ =>
        {
            var bytes = new byte[32];
            rng.NextBytes(bytes);
            return "SHA256:" + Convert.ToBase64String(bytes).TrimEnd('=');
        }).ToList();
        Cards = [.. faces, .. faces];
        rng.Shuffle(Cards);
        Solved = new bool[Cards.Length];
    }

    // On Miss the UI shows both cards briefly, then turns them back.
    public FlipResult Flip(int i)
    {
        if (Solved[i])
            return FlipResult.Ignored;
        if (i == _open)
        {
            // Turning the open card back costs a move, so peeking is not free.
            _open = null;
            Moves++;
            return FlipResult.Hidden;
        }
        if (_open is not { } other)
        {
            _open = i;
            return FlipResult.First;
        }
        _open = null;
        Moves++;
        if (Cards[i] != Cards[other])
            return FlipResult.Miss;
        Solved[i] = Solved[other] = true;
        return FlipResult.Match;
    }
}
