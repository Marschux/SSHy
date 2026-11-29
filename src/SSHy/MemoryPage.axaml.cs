using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SSHy;

// Hidden: opened by clicking the logo five times.
public partial class MemoryPage : Page
{
    MemoryGame _game = null!;
    Button[] _cards = [];
    readonly Stopwatch _clock = new();

    public MemoryPage()
    {
        InitializeComponent();
        Start();
    }

    void Start()
    {
        _game = new MemoryGame(Random.Shared);
        _clock.Reset();
        Score.Text = "Find the matching key glyphs.";
        Board.Children.Clear();
        _cards = new Button[_game.Cards.Length];
        for (var i = 0; i < _cards.Length; i++)
        {
            var index = i;
            _cards[i] = new Button { Classes = { "card" } };
            _cards[i].Click += (_, _) => Flip(index);
            Board.Children.Add(_cards[i]);
            Show(i, false);
        }
    }

    void Show(int i, bool faceUp) =>
        _cards[i].Content = faceUp ? new KeyGlyph { Fingerprint = _game.Cards[i], Width = 60, Height = 60 } : null;

    async void Flip(int i)
    {
        var first = _game.Open;
        var result = _game.Flip(i);
        if (result == FlipResult.Ignored)
            return;
        _clock.Start();
        Show(i, true);
        if (result == FlipResult.Miss)
        {
            Board.IsHitTestVisible = false;
            await Task.Delay(800);
            Show(i, false);
            Show(first!.Value, false);
            Board.IsHitTestVisible = true;
        }
        if (result != FlipResult.First)
            Score.Text = $"{_game.Moves} moves";
        if (_game.Done)
        {
            _clock.Stop();
            Score.Text = $"Solved in {_game.Moves} moves and {_clock.Elapsed.TotalSeconds:0} seconds. Perfect would be {_game.Cards.Length / 2}.";
        }
    }

    void NewGame(object? sender, RoutedEventArgs e) => Start();
}
