// <copyright file="AnalysisPipelinePersistHelpers.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.
// </copyright>

namespace Logigram1Analysis
{
    using System;
    using System.IO;
    using Microsoft.Psi;
    using Microsoft.Psi.Data;

    /// <summary>
    /// Shared stage-then-replace Dataset persist and FullSpeed run helpers for Analysis runners
    /// (<see cref="FirstUnitPipelineRunner"/> / <see cref="AlphaBetaPathPipelineRunner"/>).
    /// </summary>
    internal static class AnalysisPipelinePersistHelpers
    {
        /// <summary>
        /// Runs <paramref name="pipeline"/> at FullSpeed and wraps failures with a runner-specific prefix.
        /// </summary>
        /// <param name="pipeline">Pipeline to run.</param>
        /// <param name="failurePrefix">Prefix before <c> FullSpeed pipeline failed</c> (e.g. <c>Logic</c>, <c>AlphaBetaPath</c>).</param>
        internal static void RunFullSpeed(Pipeline pipeline, string failurePrefix)
        {
            Exception pipelineError = null;
            pipeline.PipelineExceptionNotHandled += (_, args) =>
            {
                pipelineError = args.Exception;
            };
            try
            {
                pipeline.Run(ReplayDescriptor.ReplayAll);
            }
            catch (AggregateException aggregate) when (pipelineError != null || aggregate.InnerExceptions.Count > 0)
            {
                Exception root = pipelineError ?? aggregate.Flatten().InnerException ?? aggregate;
                throw new InvalidOperationException(
                    $"{failurePrefix} FullSpeed pipeline failed: {root.GetType().Name}: {root.Message}",
                    root);
            }

            if (pipelineError != null)
            {
                throw new InvalidOperationException(
                    $"{failurePrefix} FullSpeed pipeline failed: {pipelineError.GetType().Name}: {pipelineError.Message}",
                    pipelineError);
            }
        }

        /// <summary>
        /// Stage-then-replace save of the analysis Dataset so a failed AddPartition/Save leaves the previous <c>.pds</c> intact.
        /// </summary>
        /// <param name="resolvedOutputPds">Validated absolute output <c>.pds</c> path.</param>
        /// <param name="storeRoot">PsiStore root directory for the analysis partition.</param>
        /// <param name="inputStorePath">Absolute input Casper <c>.pds</c> (SESSION_ATTR session name).</param>
        internal static void SaveAnalysisDataset(
            string resolvedOutputPds,
            string storeRoot,
            string inputStorePath)
        {
            string directory = Path.GetDirectoryName(resolvedOutputPds);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Stage then replace so a failed AddPartition/Save leaves the previous .pds intact.
            string stagingPds = resolvedOutputPds + ".staging-" + Guid.NewGuid().ToString("N");
            try
            {
                var dataset = new Dataset(
                    Path.GetFileNameWithoutExtension(resolvedOutputPds),
                    stagingPds,
                    autoSave: true);

                // SESSION_ATTR A: encode input store path/id (not hard-coded "Session").
                Session session = dataset.AddEmptySession(
                    FirstUnitPipelineRunner.FormatAnalysisSessionName(inputStorePath));
                session.AddPartitionFromPsiStoreAsync(
                    FirstUnitPipelineRunner.AnalysisStoreName,
                    storeRoot).GetAwaiter().GetResult();
                dataset.Save();

                if (File.Exists(resolvedOutputPds))
                {
                    File.Delete(resolvedOutputPds);
                }

                File.Move(stagingPds, resolvedOutputPds);
            }
            catch
            {
                if (File.Exists(stagingPds))
                {
                    try
                    {
                        File.Delete(stagingPds);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }

                throw;
            }
        }
    }
}
