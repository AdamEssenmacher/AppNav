namespace AdamE.AppNav.Tests.Routing;

internal static class AllocationMeasurement
{
    // Runtime activity on the measuring thread can add bytes to a round. Take the lowest result from five rounds.
    // Preparing fresh inputs and creating the delegates both happen outside the measured interval.
    internal static long LeastBytesPerCall(int calls, Action<int> invoke, Action? prepareRound = null)
    {
        long least = long.MaxValue;
        for (var round = 0; round < 5; round++)
        {
            prepareRound?.Invoke();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < calls; i++)
                invoke(i);

            least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - before) / calls);
        }

        return least;
    }
}
