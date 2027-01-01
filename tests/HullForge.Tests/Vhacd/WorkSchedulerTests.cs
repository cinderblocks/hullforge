using System;
using System.Threading;
using System.Threading.Tasks;
using HullForge.Vhacd;
using NUnit.Framework;

namespace HullForge.Tests.Vhacd
{
    [TestFixture]
    public class WorkSchedulerTests
    {
        private static readonly int[] DegreesOfParallelism = { 1, 2, 4, 0 };

        [TestCaseSource(nameof(DegreesOfParallelism))]
        public void Every_index_below_the_inline_threshold_runs_exactly_once(int degree)
        {
            var results = new int[100]; // below WorkScheduler's own inline threshold.
            var hitCount = new int[100];

            WorkScheduler.ForEach(results.Length, i =>
            {
                results[i] = i * i;
                Interlocked.Increment(ref hitCount[i]);
            }, degree, CancellationToken.None);

            for (int i = 0; i < results.Length; i++)
            {
                Assert.That(results[i], Is.EqualTo(i * i), $"index {i}");
                Assert.That(hitCount[i], Is.EqualTo(1), $"index {i}");
            }
        }

        [TestCaseSource(nameof(DegreesOfParallelism))]
        public void Every_index_above_the_inline_threshold_runs_exactly_once(int degree)
        {
            const int count = 10_000; // above the inline threshold, forces real task fan-out for degree > 1.
            var results = new int[count];
            var hitCount = new int[count];

            WorkScheduler.ForEach(count, i =>
            {
                results[i] = i * 2;
                Interlocked.Increment(ref hitCount[i]);
            }, degree, CancellationToken.None);

            for (int i = 0; i < count; i++)
            {
                Assert.That(results[i], Is.EqualTo(i * 2), $"index {i}");
                Assert.That(hitCount[i], Is.EqualTo(1), $"index {i}");
            }
        }

        [Test]
        public void A_zero_count_is_a_no_op()
        {
            bool called = false;
            WorkScheduler.ForEach(0, _ => called = true, maxDegreeOfParallelism: 4, CancellationToken.None);
            Assert.That(called, Is.False);
        }

        [Test]
        public void Cancellation_before_the_batch_starts_is_observed()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.Throws<OperationCanceledException>(() =>
                WorkScheduler.ForEach(10_000, _ => { }, maxDegreeOfParallelism: 4, cts.Token));
        }

        [Test]
        public void Cancellation_mid_batch_stops_further_work_and_throws()
        {
            const int count = 50_000;
            using var cts = new CancellationTokenSource();
            var started = new int[count];

            Assert.Throws<OperationCanceledException>(() =>
                WorkScheduler.ForEach(count, i =>
                {
                    Interlocked.Increment(ref started[i]);
                    if (i == 0)
                    {
                        cts.Cancel();
                    }

                    Thread.Sleep(0);
                }, maxDegreeOfParallelism: 4, cts.Token));

            // Not every index necessarily ran - that is the point of canceling - but nothing ran twice.
            foreach (int hit in started)
            {
                Assert.That(hit, Is.LessThanOrEqualTo(1));
            }
        }

        [Test]
        public void An_exception_from_one_item_propagates_and_stops_the_batch()
        {
            const int count = 10_000;
            var thrown = new InvalidOperationException("boom");

            InvalidOperationException? caught = Assert.Throws<InvalidOperationException>(() =>
                WorkScheduler.ForEach(count, i =>
                {
                    if (i == count / 2)
                    {
                        throw thrown;
                    }
                }, maxDegreeOfParallelism: 4, CancellationToken.None));

            Assert.That(caught, Is.SameAs(thrown));
        }

        [TestCaseSource(nameof(DegreesOfParallelism))]
        public async Task Concurrent_items_never_observe_each_others_partial_writes(int degree)
        {
            // Deliberately adversarial: each item writes to a shared array it does NOT own, in a way
            // that would corrupt another item's slot if the scheduler ever let two workers touch
            // indices outside their own assignment. WorkScheduler's contract is narrower than this
            // (each body call only ever receives its own index - it is on the caller to only write
            // its own slot), so this test instead checks the scheduler's own bookkeeping: run many
            // small batches back to back from multiple threads, at high degree, and confirm no task
            // from one ForEach call leaks into the results of another.
            const int batches = 20;
            const int itemsPerBatch = 2_000;

            var tasks = new Task[batches];
            var allResults = new int[batches][];
            for (int b = 0; b < batches; b++)
            {
                int batchId = b;
                allResults[b] = new int[itemsPerBatch];
                tasks[b] = Task.Run(() =>
                {
                    WorkScheduler.ForEach(itemsPerBatch, i => allResults[batchId][i] = batchId * 1_000_000 + i,
                        degree, CancellationToken.None);
                });
            }

            await Task.WhenAll(tasks);

            for (int b = 0; b < batches; b++)
            {
                for (int i = 0; i < itemsPerBatch; i++)
                {
                    Assert.That(allResults[b][i], Is.EqualTo(b * 1_000_000 + i), $"batch {b}, index {i}");
                }
            }
        }
    }
}
