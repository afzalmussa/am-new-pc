using AMNewPC.Core.Backup;
using AMNewPC.Core.Files;
using AMNewPC.Core.Logging;

namespace AMNewPC.Core.Unpack;

public interface IUnpackWriter
{
    Task<UnpackResult> RunAsync(UnpackPlan plan, IProgress<UnpackProgress>? progress, CancellationToken cancellationToken);
}

/// <summary>
/// Copies a backup's files into this PC's folders, following an <see cref="UnpackPlan"/>. Each file is
/// checked twice: as it's read from the drive against the fingerprint taken on the old PC, and once
/// it's on this PC. Never replaces or deletes anything that was already here, and never changes the backup.
/// </summary>
public sealed class UnpackWriter(IAppLog log, bool dryRun) : IUnpackWriter
{
    public Task<UnpackResult> RunAsync(UnpackPlan plan, IProgress<UnpackProgress>? progress, CancellationToken cancellationToken) =>
        Task.Run(() => Run(plan, progress, cancellationToken), CancellationToken.None);

    private UnpackResult Run(UnpackPlan plan, IProgress<UnpackProgress>? progress, CancellationToken cancellationToken)
    {
        var work = plan.ToCopy.ToList();
        var bytesTotal = work.Sum(w => w.File.Size);
        var problems = new List<FileProblem>(plan.Problems);
        var renamed = new List<string>();
        log.Info($"Unpacking {work.Count} files ({bytesTotal} bytes) from {plan.Backup.Folder}.");

        if (dryRun)
        {
            foreach (var item in work)
            {
                log.Info($"Test mode: would copy {item.Source} to {item.Target}.");
            }

            return new UnpackResult(UnpackOutcome.Done, work.Count, bytesTotal, plan.AlreadyThere,
                work.Where(w => w.Action == UnpackAction.CopyRenamed).Select(w => w.Target).ToList(), problems, DryRun: true);
        }

        var outcome = UnpackOutcome.Done;
        var copied = 0;
        long bytesDone = 0;
        for (var i = 0; i < work.Count; i++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                outcome = UnpackOutcome.Stopped;
                break;
            }

            var item = work[i];
            progress?.Report(new UnpackProgress(BackupStage.Copying, i, work.Count, bytesDone, bytesTotal, item.File.Path));
            var target = item.Target;
            try
            {
                string hash;
                try
                {
                    hash = SafeCopy.Copy(item.Source, target, item.File.LastWriteUtc, cancellationToken);
                }
                catch (IOException ex) when (SafeCopy.IsAlreadyThere(ex) || File.Exists(target))
                {
                    // Something with that name appeared since the plan was made. Use a free name instead.
                    target = UnpackPlanner.FreeName(item.Target, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                    hash = SafeCopy.Copy(item.Source, target, item.File.LastWriteUtc, cancellationToken);
                }

                if (hash != item.File.Sha256)
                {
                    // The file on the drive isn't what was backed up. Our copy of it is removed; the backup is left as it is.
                    log.Warning($"{item.Source} doesn't match the fingerprint taken on the old PC, so it wasn't unpacked.");
                    SafeCopy.TryDelete(target);
                    problems.Add(new FileProblem(item.File.Folder, item.File.Path, UnpackText.ProblemChangedOnDrive));
                    continue;
                }

                if (new FileInfo(target).Length != item.File.Size || SafeCopy.Hash(target, cancellationToken) != hash)
                {
                    log.Warning($"The copy at {target} didn't match the backup, so it was removed.");
                    SafeCopy.TryDelete(target);
                    problems.Add(new FileProblem(item.File.Folder, item.File.Path, UnpackText.ProblemDidNotMatch));
                    continue;
                }

                copied++;
                bytesDone += item.File.Size;
                if (!string.Equals(target, item.Target, StringComparison.Ordinal) || item.Action == UnpackAction.CopyRenamed)
                {
                    renamed.Add(target);
                }

                log.Info($"Unpacked {item.Source} to {target}.");
            }
            catch (OperationCanceledException)
            {
                outcome = UnpackOutcome.Stopped;
                break;
            }
            catch (Exception ex) when (SafeCopy.IsDriveGone(ex))
            {
                log.Error($"A drive stopped working while unpacking {item.Source}.", ex);
                outcome = UnpackOutcome.DriveProblem;
                break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.Warning($"Couldn't unpack {item.Source} to {target}: {ex.Message}");
                problems.Add(new FileProblem(item.File.Folder, item.File.Path, ex is UnauthorizedAccessException ? UnpackText.ProblemNotAllowed : UnpackText.ProblemCouldNotCopy));
            }
        }

        progress?.Report(new UnpackProgress(BackupStage.Finishing, copied, work.Count, bytesDone, bytesTotal, ""));
        if (outcome == UnpackOutcome.Done && problems.Count > 0)
        {
            outcome = UnpackOutcome.DoneWithProblems;
        }

        log.Info($"Unpack from {plan.Backup.Folder} ended: {outcome}. Copied {copied}, already here {plan.AlreadyThere}, renamed {renamed.Count}, problems {problems.Count}.");
        return new UnpackResult(outcome, copied, bytesDone, plan.AlreadyThere, renamed, problems, false);
    }
}
