using SSHy;

namespace SSHy.Tests;

public class MemoryGameTests
{
    [Fact]
    public void Pairs_match_misses_count_and_game_ends()
    {
        var game = new MemoryGame(new Random(1), pairs: 2);
        Assert.Equal(4, game.Cards.Distinct().Count() * 2);

        var a = 0;
        var pair = Array.FindIndex(game.Cards, 1, c => c == game.Cards[a]);
        var other = Enumerable.Range(1, 3).First(i => i != pair);

        Assert.Equal(FlipResult.First, game.Flip(a));
        Assert.Equal(FlipResult.Hidden, game.Flip(a));
        Assert.Equal(1, game.Moves);
        Assert.Equal(FlipResult.First, game.Flip(a));
        Assert.Equal(FlipResult.Miss, game.Flip(other));
        Assert.Equal(FlipResult.First, game.Flip(a));
        Assert.Equal(FlipResult.Match, game.Flip(pair));
        Assert.Equal(FlipResult.Ignored, game.Flip(pair));
        Assert.False(game.Done);

        var rest = Enumerable.Range(0, 4).Where(i => !game.Solved[i]).ToArray();
        game.Flip(rest[0]);
        Assert.Equal(FlipResult.Match, game.Flip(rest[1]));
        Assert.True(game.Done);
        Assert.Equal(4, game.Moves);
    }
}
