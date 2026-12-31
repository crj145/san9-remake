using Godot;

namespace San9.Client.Godot;

/// <summary>Gives every button the original interface confirmation cue.</summary>
public partial class UiClickSounds : Node
{
    private const string ClickRole = "ui-confirm";
    private static readonly IReadOnlyDictionary<string, string> ClickSounds = new Dictionary<string, string>
    {
        [ClickRole] = "shared/sound-effects/positive-result.wav"
    };
    public string ContentRoot { get; init; } = "";
    public Func<bool> SoundEnabled { get; init; } = () => true;
    private readonly HashSet<BaseButton> _watched = [];
    private AudioStreams? _streams;
    private AudioStreamPlayer _player = null!;

    public override void _Ready()
    {
        _player = new AudioStreamPlayer { MaxPolyphony = 4 };
        AddChild(_player);
        GetTree().NodeAdded += Watch;
        GetTree().NodeRemoved += Forget;
        Collect(GetTree().Root);
    }

    private void Collect(Node node)
    {
        Watch(node);
        foreach (Node child in node.GetChildren()) Collect(child);
    }

    private void Watch(Node node)
    {
        if (node is not BaseButton button || !_watched.Add(button)) return;
        button.Pressed += Play;
    }

    private void Forget(Node node)
    {
        if (node is not BaseButton button || !_watched.Remove(button)) return;
        if (IsInstanceValid(button)) button.Pressed -= Play;
    }

    private void Play()
    {
        if (!SoundEnabled()) return;
        _streams ??= new AudioStreams(ContentRoot, ClickSounds);
        if (_streams.Get(ClickRole, loop: false) is not { } stream) return;
        _player.Stream = stream;
        _player.Play();
    }

    public override void _ExitTree()
    {
        GetTree().NodeAdded -= Watch;
        GetTree().NodeRemoved -= Forget;
        foreach (BaseButton button in _watched)
            if (IsInstanceValid(button)) button.Pressed -= Play;
        _watched.Clear();
        if (_player is not null)
        {
            _player.Stop();
            _player.Stream = null;
        }
        _streams?.Dispose();
        _streams = null;
    }
}