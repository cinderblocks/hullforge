using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace HullForge.Vhacd
{
    // Not a port: upstream's own `ThreadPool` (VHACD.h lines 5679-5795, a std::thread pool of 8) is
    // explicitly out of scope per DESIGN.md section 1.4's survey table - ".NET Task replaces it." This
    // is that replacement: a bounded fork-join scheduler for the three parallel sites DESIGN.md section
    // 5 rule 3 names (VhacdDecomposer's plane-split batch, and Merge.cs's cost matrix and per-merge
    // re-cost loop), satisfying that rule's actual requirements directly rather than porting a design
    // meant for a different runtime:
    //  - "fork-join with a fixed work list": `ForEach`'s work list is the caller-supplied index range
    //    0..count-1, fixed for the whole call.
    //  - "results written to pre-allocated slots by index": every call site has `body` write into an
    //    array the caller owns, indexed by the same `i` the scheduler hands it - never read back by
    //    `ForEach` itself.
    //  - "the join happens before anything reads them": `ForEach` does not return until every worker
    //    has finished, via a plain `Task.WaitAll`.
    //  - "no dedicated threads, no statics": workers are `Task.Run` closures, nothing held between
    //    calls.
    //  - "bounded": rather than an unbounded task count gated by a `SemaphoreSlim`, exactly
    //    `min(effective degree, count)` worker tasks are ever created, each pulling the next unclaimed
    //    index off a shared `Interlocked`-incremented counter until none remain. This is a tighter
    //    bound than a semaphore (a fixed task count, not a fixed number of tasks *running at once* out
    //    of a larger pool) and also load-balances naturally across work items of uneven cost (a voxel
    //    patch's plane split, or a merge pair's fast-vs-slow cost path, are not uniform work), which a
    //    simple chunk-per-worker split would not.
    //  - Determinism (DESIGN.md section 5 rule 2): since every worker only ever writes to the slot its
    //    own index owns, and no worker reads another index's slot, the final array is identical
    //    regardless of which thread processed which index or in what order - the one property this
    //    whole design exists to preserve under `MaxDegreeOfParallelism` 1 through "all processors".
    //  - Below a tiny fixed item count (`InlineThreshold`, currently 2 - a single item has nothing to
    //    split across workers), `ForEach` runs inline on the calling thread regardless of the requested
    //    degree, rather than paying fork-join overhead for work that will never arrive. Measured
    //    against `SphereHighRes` at default options (DESIGN.md's own M7 benchmark fixture): raising
    //    this past a handful of items quietly defeats most of the real speedup, because
    //    VhacdDecomposer's plane-split batches are small and expensive at shallow recursion depth
    //    (few voxel patches, each large) and only become numerous once they are also cheap (many
    //    patches, each tiny) - a higher threshold inlines exactly the batches whose size is small
    //    but whose per-item cost is largest. At `InlineThreshold = 2`, `SplittingHulls` sped up
    //    ~2.8x and `MergingHulls` ~2.8x at 4 threads, for an overall ~2.06x on the whole decomposition
    //    (voxelization itself is sequential and not one of the three parallel sites, so it sets a
    //    floor under the overall number no matter how well the parallel stages scale).
    internal static class WorkScheduler
    {
        private const int InlineThreshold = 2;

        /// <summary>
        /// Calls <paramref name="body"/> once for each index in <c>0..count-1</c>, possibly from
        /// multiple threads at once, and does not return until every call has finished.
        /// <paramref name="maxDegreeOfParallelism"/> follows <see cref="DecompositionOptions.MaxDegreeOfParallelism"/>'s
        /// own convention: 0 means one worker per processor, 1 forces strictly sequential execution
        /// (the same code path <paramref name="body"/> would have run on a single thread with no
        /// scheduler involved at all).
        /// </summary>
        public static void ForEach(int count, Action<int> body, int maxDegreeOfParallelism, CancellationToken cancellationToken)
        {
            if (count <= 0)
            {
                return;
            }

            int effectiveDegree = maxDegreeOfParallelism == 0 ? Environment.ProcessorCount : maxDegreeOfParallelism;

            if (effectiveDegree <= 1 || count < InlineThreshold)
            {
                for (int i = 0; i < count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    body(i);
                }

                return;
            }

            int workerCount = Math.Min(effectiveDegree, count);
            int nextIndex = -1;
            Exception? firstFailure = null;
            var failureLock = new object();

            var workers = new Task[workerCount];
            for (int w = 0; w < workerCount; w++)
            {
                workers[w] = Task.Run(() =>
                {
                    while (true)
                    {
                        int i = Interlocked.Increment(ref nextIndex);
                        if (i >= count)
                        {
                            return;
                        }

                        if (cancellationToken.IsCancellationRequested || Volatile.Read(ref firstFailure) is not null)
                        {
                            return;
                        }

                        try
                        {
                            body(i);
                        }
                        catch (Exception ex)
                        {
                            lock (failureLock)
                            {
                                firstFailure ??= ex;
                            }

                            return;
                        }
                    }
                });
            }

            Task.WaitAll(workers);

            if (firstFailure is not null)
            {
                ExceptionDispatchInfo.Capture(firstFailure).Throw();
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
