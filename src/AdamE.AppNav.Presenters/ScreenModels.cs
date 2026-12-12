using System.Collections.Concurrent;
using AdamE.AppNav.Leases;

namespace AdamE.AppNav.Presenters;

/// <summary>
/// One model per lease across all surfaces of a presenter. The factory runs on the UI dispatcher and
/// registers resource cleanup with the lease, including any dispatch needed for UI-bound resources.
/// </summary>
internal sealed class ScreenModels<TModel> where TModel : class
{
    private readonly Func<RouteEntryLease, TModel> _create;
    private readonly ConcurrentDictionary<RouteEntryLease, TModel> _models = new();

    public ScreenModels(Func<RouteEntryLease, TModel> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        _create = create;
    }

    // One presentation turn initializes models. Cleanup from previous turns can run concurrently.
    public RouteEntryLease Prepare(RouteEntryLeases leases, string entryId)
    {
        var lease = leases.GetOrOpen(entryId, out bool opened);
        if (opened)
        {
            try
            {
                var model = _create(lease) ?? throw new InvalidOperationException("The screen model factory returned null.");
                lease.Own(() =>
                {
                    _models.TryRemove(lease, out _);
                    return ValueTask.CompletedTask;
                });
                _models[lease] = model;
            }
            finally
            {
                lease.Close();
            }
        }

        return lease;
    }

    // The caller holds an attachment through the entire use of the returned model.
    public TModel Get(RouteEntryLease lease) => _models.TryGetValue(lease, out var model)
        ? model
        : throw new InvalidOperationException("The presenter does not own this screen model.");
}
