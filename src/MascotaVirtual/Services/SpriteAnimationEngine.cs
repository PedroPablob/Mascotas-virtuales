using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MascotaVirtual.Models;

namespace MascotaVirtual.Services;

public sealed class SpriteAnimationEngine : IDisposable
{
    private static readonly Dictionary<SemanticAnimation, string[]> SemanticCandidates = new()
    {
        [SemanticAnimation.Show] = new[] { "Show", "Greeting", "Greet" },
        [SemanticAnimation.Hide] = new[] { "Hide", "GoodBye", "Goodbye" },
        [SemanticAnimation.Greet] = new[] { "Greeting", "Greet", "Wave", "Show" },
        [SemanticAnimation.Wave] = new[] { "Wave", "Greeting", "Greet" },
        [SemanticAnimation.Idle] = new[] { "Idle1_1", "Idle", "Idle0", "Idle(1)", "RestPose" },
        [SemanticAnimation.Suggest] = new[] { "Suggest", "Explain", "GestureRight", "GetAttention", "Alert" },
        [SemanticAnimation.Explain] = new[] { "Explain", "Suggest", "GestureLeft", "GestureRight" },
        [SemanticAnimation.Think] = new[] { "Thinking", "Think", "Process", "Processing" },
        [SemanticAnimation.Alert] = new[] { "Alert", "GetAttention", "GetAttentionMinor", "Surprised", "ClickedOn" },
        [SemanticAnimation.Pleased] = new[] { "Pleased", "Congratulate", "Acknowledge", "CharacterSucceeds" },
        [SemanticAnimation.Search] = new[] { "Searching", "Search", "CheckingSomething", "LookRight" },
        [SemanticAnimation.Write] = new[] { "Writing", "Write", "Print" },
        [SemanticAnimation.Music] = new[] { "Congratulate", "DoMagic1", "Pleased", "GetArtsy", "IdleTailWagA", "Wave", "Celebrity" },
        [SemanticAnimation.Goodbye] = new[] { "GoodBye", "Goodbye", "Wave", "Hide" }
    };

    private readonly SpeechService _speechService;
    private readonly DispatcherTimer _frameTimer;
    private readonly DispatcherTimer _idleTimer;
    private readonly Random _rng = new();

    private CharacterPack? _pack;
    private BitmapSource? _spriteSheet;
    private readonly List<System.Windows.Controls.Image> _overlayImages = new();
    private Grid? _hostGrid;

    private AgentAnimation? _currentAnimation;
    private string _currentAnimationName = string.Empty;
    private int _currentFrameIndex;
    private bool _exiting;
    private Action? _onAnimationCompleted;

    public CharacterPack? CurrentPack => _pack;

    public SpriteAnimationEngine(SpeechService speechService)
    {
        _speechService = speechService;

        _frameTimer = new DispatcherTimer(DispatcherPriority.Render);
        _frameTimer.Tick += OnFrameTick;

        _idleTimer = new DispatcherTimer();
        _idleTimer.Tick += OnIdleTick;
        ScheduleNextIdle();
    }

    public void AttachHost(Grid hostGrid)
    {
        _hostGrid = hostGrid;
        RebuildOverlayLayers();
    }

    public void LoadCharacter(CharacterPack pack)
    {
        _frameTimer.Stop();
        _pack = pack;
        _currentAnimation = null;
        _currentFrameIndex = 0;

        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri(pack.MapPath, UriKind.Absolute);
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        _spriteSheet = bmp;

        RebuildOverlayLayers();
        PlaySemantic(SemanticAnimation.Show);
    }

    public string? ResolveAnimationName(CharacterPack pack, SemanticAnimation semantic)
    {
        var animations = pack.Definition.Animations;
        if (SemanticCandidates.TryGetValue(semantic, out var candidates))
        {
            foreach (var candidate in candidates)
            {
                if (animations.ContainsKey(candidate))
                    return candidate;
            }
        }

        if (semantic == SemanticAnimation.Idle)
        {
            var anyIdle = animations.Keys.FirstOrDefault(k => k.StartsWith("Idle", StringComparison.OrdinalIgnoreCase));
            if (anyIdle is not null) return anyIdle;
        }

        return animations.Keys.FirstOrDefault();
    }

    public void PlaySemantic(SemanticAnimation semantic, Action? onCompleted = null)
    {
        if (_pack is null) return;
        var resolved = ResolveAnimationName(_pack, semantic);
        if (!string.IsNullOrWhiteSpace(resolved))
        {
            PlayAnimation(resolved, onCompleted);
        }
    }

    public void PlayRandomTrick()
    {
        if (_pack is null) return;
        var tricks = _pack.Definition.Animations.Keys
            .Where(k => !k.StartsWith("Idle", StringComparison.OrdinalIgnoreCase) &&
                        !k.Equals("Hide", StringComparison.OrdinalIgnoreCase) &&
                        !k.Equals("Show", StringComparison.OrdinalIgnoreCase) &&
                        !k.Equals("RestPose", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (tricks.Count == 0) return;
        var pick = tricks[_rng.Next(tricks.Count)];
        PlayAnimation(pick);
    }

    public void PlayAnimation(string animationName, Action? onCompleted = null)
    {
        if (_pack is null) return;
        if (!_pack.Definition.Animations.TryGetValue(animationName, out var anim) || anim.Frames.Count == 0)
        {
            onCompleted?.Invoke();
            return;
        }

        _frameTimer.Stop();
        _currentAnimation = anim;
        _currentAnimationName = animationName;
        _currentFrameIndex = 0;
        _exiting = false;
        _onAnimationCompleted = onCompleted;

        RenderCurrentFrame();
    }

    public void RequestExitCurrentAnimation()
    {
        _exiting = true;
    }

    private void OnFrameTick(object? sender, EventArgs e)
    {
        _frameTimer.Stop();
        if (_currentAnimation is null || _pack is null) return;

        var frames = _currentAnimation.Frames;
        if (_currentFrameIndex < 0 || _currentFrameIndex >= frames.Count)
        {
            FinishAnimation();
            return;
        }

        var frame = frames[_currentFrameIndex];
        int nextIndex = _currentFrameIndex + 1;

        if (_exiting && frame.ExitBranch.HasValue)
        {
            nextIndex = frame.ExitBranch.Value;
        }
        else if (frame.Branching?.Branches is { Count: > 0 } branches)
        {
            int roll = _rng.Next(100);
            int cumulative = 0;
            foreach (var b in branches)
            {
                cumulative += b.Weight;
                if (roll <= cumulative)
                {
                    nextIndex = b.FrameIndex;
                    break;
                }
            }
        }

        if (nextIndex < 0 || nextIndex >= frames.Count)
        {
            FinishAnimation();
            return;
        }

        _currentFrameIndex = nextIndex;
        RenderCurrentFrame();
    }

    private void FinishAnimation()
    {
        _frameTimer.Stop();
        var callback = _onAnimationCompleted;
        _onAnimationCompleted = null;

        if (!_currentAnimationName.Equals("RestPose", StringComparison.OrdinalIgnoreCase) &&
            _pack?.Definition.Animations.ContainsKey("RestPose") == true)
        {
            PlayAnimation("RestPose");
        }

        callback?.Invoke();
    }

    private void RenderCurrentFrame()
    {
        if (_pack is null || _spriteSheet is null || _currentAnimation is null) return;
        if (_currentFrameIndex < 0 || _currentFrameIndex >= _currentAnimation.Frames.Count) return;

        var frame = _currentAnimation.Frames[_currentFrameIndex];
        int fw = _pack.Definition.FrameWidth;
        int fh = _pack.Definition.FrameHeight;

        if (!string.IsNullOrWhiteSpace(frame.Sound))
        {
            _speechService.PlayCharacterSound(_pack, frame.Sound);
        }

        for (int layer = 0; layer < _overlayImages.Count; layer++)
        {
            var imgControl = _overlayImages[layer];
            if (frame.Images is not null &&
                layer < frame.Images.Count &&
                frame.Images[layer].Length >= 2)
            {
                int x = frame.Images[layer][0];
                int y = frame.Images[layer][1];
                if (x >= 0 && y >= 0 &&
                    x + fw <= _spriteSheet.PixelWidth &&
                    y + fh <= _spriteSheet.PixelHeight)
                {
                    var cropped = new CroppedBitmap(_spriteSheet, new Int32Rect(x, y, fw, fh));
                    cropped.Freeze();
                    imgControl.Source = cropped;
                    imgControl.Visibility = Visibility.Visible;
                    continue;
                }
            }

            imgControl.Source = null;
            imgControl.Visibility = Visibility.Collapsed;
        }

        int duration = Math.Max(20, frame.Duration);
        _frameTimer.Interval = TimeSpan.FromMilliseconds(duration);
        _frameTimer.Start();
    }

    private void OnIdleTick(object? sender, EventArgs e)
    {
        ScheduleNextIdle();
        if (_pack is null) return;
        if (!string.IsNullOrEmpty(_currentAnimationName) &&
            !_currentAnimationName.Equals("RestPose", StringComparison.OrdinalIgnoreCase) &&
            !_currentAnimationName.StartsWith("Idle", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var idles = _pack.Definition.Animations.Keys
            .Where(k => k.StartsWith("Idle", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (idles.Count > 0)
        {
            PlayAnimation(idles[_rng.Next(idles.Count)]);
        }
    }

    private void ScheduleNextIdle()
    {
        _idleTimer.Interval = TimeSpan.FromSeconds(_rng.Next(12, 26));
        _idleTimer.Start();
    }

    private void RebuildOverlayLayers()
    {
        if (_hostGrid is null || _pack is null) return;

        _hostGrid.Children.Clear();
        _overlayImages.Clear();

        int fw = _pack.Definition.FrameWidth;
        int fh = _pack.Definition.FrameHeight;
        _hostGrid.Width = fw;
        _hostGrid.Height = fh;

        int overlayCount = Math.Max(1, _pack.Definition.OverlayCount);
        for (int i = 0; i < overlayCount; i++)
        {
            var img = new System.Windows.Controls.Image
            {
                Width = fw,
                Height = fh,
                Stretch = Stretch.Fill,
                SnapsToDevicePixels = true
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
            _overlayImages.Add(img);
            _hostGrid.Children.Add(img);
        }
    }

    public void Dispose()
    {
        _frameTimer.Stop();
        _idleTimer.Stop();
    }
}
