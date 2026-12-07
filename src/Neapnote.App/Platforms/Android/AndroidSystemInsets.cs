using Neapnote.Core.Platform;

namespace Neapnote.App;

/// <summary>Holds the window insets that <see cref="MainActivity"/> measures and hands them to the Ui.</summary>
internal sealed class AndroidSystemInsets : ISystemInsets
{
    private readonly object _gate = new();
    private SystemInsets _current = SystemInsets.None;

    public SystemInsets Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public event Action? Changed;

    public void Update(SystemInsets insets)
    {
        lock (_gate)
        {
            if (insets == _current)
            {
                return;
            }

            _current = insets;
        }

        Changed?.Invoke();
    }
}
