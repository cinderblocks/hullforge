using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using HullForge.Tests.Fixtures;
using NUnit.Framework;

namespace HullForge.Tests
{
    [TestFixture]
    public class ConvexDecompositionTests
    {
        [Test]
        public void Decompose_runs_synchronously_and_returns_hulls()
        {
            TriangleMesh mesh = MeshFixtures.Box();

            DecompositionResult result = ConvexDecomposition.Decompose(mesh);

            Assert.That(result.Hulls, Is.Not.Empty);
        }

        [Test]
        public async Task DecomposeAsync_returns_before_the_decomposition_finishes()
        {
            // Sphere takes several seconds (voxelize, split, merge); Box would finish too fast for the
            // "still running" check below to mean anything.
            TriangleMesh mesh = MeshFixtures.Sphere();

            Task<DecompositionResult> task = ConvexDecomposition.DecomposeAsync(mesh);

            await Task.Delay(50);
            Assert.That(task.IsCompleted, Is.False,
                "DecomposeAsync should not block the calling thread - the decomposition should still be running on the thread pool.");

            DecompositionResult result = await task;
            Assert.That(result.Hulls, Is.Not.Empty);
        }

        [Test]
        public void DecomposeAsync_does_not_deadlock_under_a_single_threaded_SynchronizationContext()
        {
            TriangleMesh mesh = MeshFixtures.Box();
            SynchronizationContext? previous = SynchronizationContext.Current;
            var context = new SingleThreadedSynchronizationContext();
            DecompositionResult? result = null;
            Exception? failure = null;

            async void RunAndCompleteContext()
            {
                try
                {
                    result = await ConvexDecomposition.DecomposeAsync(mesh);
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    context.Complete();
                }
            }

            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                RunAndCompleteContext();

                // If the continuation after `await DecomposeAsync(...)` needed this very thread to pump
                // the context to make progress - the deadlock shape a naive implementation can hit -
                // this call would block forever, since nothing else services the queue. DecomposeAsync
                // runs on a detached Task.Run, so the continuation can always post here and this drains.
                context.RunUntilComplete();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }

            Assert.That(failure, Is.Null, failure?.ToString());
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Hulls, Is.Not.Empty);
        }

        /// <summary>A minimal single-threaded <see cref="SynchronizationContext"/>: posted callbacks queue up and only run when <see cref="RunUntilComplete"/> pumps them, on whatever thread calls that - the shape every UI and classic-ASP.NET context shares, and the one a naive async implementation can deadlock against.</summary>
        private sealed class SingleThreadedSynchronizationContext : SynchronizationContext
        {
            private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();

            public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

            public void RunUntilComplete()
            {
                while (_queue.TryTake(out var item, Timeout.Infinite))
                {
                    item.Callback(item.State);
                }
            }

            public void Complete() => _queue.CompleteAdding();
        }
    }
}
