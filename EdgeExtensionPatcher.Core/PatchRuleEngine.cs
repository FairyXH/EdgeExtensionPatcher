namespace EdgeExtensionPatcher.Core;

public static class PatchRuleEngine
{
    public static List<RuleEvaluation> Evaluate(ReadOnlySpan<byte> data, PeImage pe, PatchProfile profile)
    {
        var text = data.Slice(pe.TextFileOffset, pe.TextSize);
        var results = new List<RuleEvaluation>(profile.Rules.Count);
        foreach (var rule in profile.Rules)
        {
            results.Add(EvaluateRule(text, pe, rule));
        }

        return results;
    }

    private static RuleEvaluation EvaluateRule(ReadOnlySpan<byte> text, PeImage pe, RuleDefinition rule)
    {
        var matches = new Dictionary<int, (SignatureDefinition Signature, int MatchOffset)>();
        foreach (var signature in rule.Signatures)
        {
            BytePattern pattern;
            try
            {
                pattern = signature.GetPattern();
            }
            catch (Exception ex)
            {
                return new RuleEvaluation
                {
                    RuleId = rule.Id,
                    Title = rule.Title,
                    State = RuleState.Invalid,
                    Detail = $"无效特征：{ex.Message}",
                };
            }

            foreach (var localOffset in pattern.FindMatches(text))
            {
                if (!matches.ContainsKey(localOffset))
                {
                    matches[localOffset] = (signature, localOffset);
                }
            }
        }

        if (matches.Count == 0)
        {
            return new RuleEvaluation
            {
                RuleId = rule.Id,
                Title = rule.Title,
                State = RuleState.Missing,
                Detail = "未找到唯一特征。",
            };
        }

        if (matches.Count > 1)
        {
            var addresses = string.Join(", ", matches.Keys.OrderBy(x => x).Select(x => $"0x{pe.TextVirtualAddress + x:X}"));
            return new RuleEvaluation
            {
                RuleId = rule.Id,
                Title = rule.Title,
                State = RuleState.Ambiguous,
                Detail = $"特征命中多个地址：{addresses}",
            };
        }

        var (matchedSignature, matchOffset) = matches.Single().Value;
        var state = EvaluateState(text, matchOffset, matchedSignature);
        return state switch
        {
            RuleState.Original or RuleState.Patched => new RuleEvaluation
            {
                RuleId = rule.Id,
                Title = rule.Title,
                State = state,
                Rva = pe.TextVirtualAddress + matchOffset,
                FileOffset = pe.TextFileOffset + matchOffset,
            },
            RuleState.Mixed => new RuleEvaluation
            {
                RuleId = rule.Id,
                Title = rule.Title,
                State = RuleState.Mixed,
                Rva = pe.TextVirtualAddress + matchOffset,
                FileOffset = pe.TextFileOffset + matchOffset,
                Detail = "补丁字节处于混合状态。",
            },
            _ => new RuleEvaluation
            {
                RuleId = rule.Id,
                Title = rule.Title,
                State = RuleState.Invalid,
                Rva = pe.TextVirtualAddress + matchOffset,
                FileOffset = pe.TextFileOffset + matchOffset,
                Detail = "目标字节与规则的原始值或补丁值都不匹配。",
            },
        };
    }

    private static RuleState EvaluateState(ReadOnlySpan<byte> text, int matchOffset, SignatureDefinition signature)
    {
        var originalCount = 0;
        var patchedCount = 0;
        foreach (var edit in signature.Edits)
        {
            var original = edit.OriginalBytes;
            var patched = edit.PatchedBytes;
            var offset = matchOffset + edit.Offset;
            if (offset < 0 || offset + Math.Max(original.Length, patched.Length) > text.Length)
            {
                return RuleState.Invalid;
            }

            if (text.Slice(offset, original.Length).SequenceEqual(original))
            {
                originalCount++;
            }
            else if (text.Slice(offset, patched.Length).SequenceEqual(patched))
            {
                patchedCount++;
            }
            else
            {
                return RuleState.Invalid;
            }
        }

        if (originalCount == signature.Edits.Count)
        {
            return RuleState.Original;
        }

        if (patchedCount == signature.Edits.Count)
        {
            return RuleState.Patched;
        }

        return RuleState.Mixed;
    }

    public static void Apply(byte[] data, PeImage pe, PatchProfile profile, IReadOnlyList<RuleEvaluation> evaluations)
    {
        foreach (var rule in profile.Rules)
        {
            var evaluation = evaluations.Single(e => e.RuleId == rule.Id);
            if (evaluation.State != RuleState.Original || evaluation.FileOffset is null)
            {
                throw new EdgePatchException($"规则 {rule.Id} 不处于可修补状态（{evaluation.State}）。");
            }

            var matchedSignature = rule.Signatures.FirstOrDefault(s =>
            {
                try
                {
                    return s.GetPattern().MatchesAt(
                        data.AsSpan(pe.TextFileOffset, pe.TextSize),
                        evaluation.FileOffset.Value - pe.TextFileOffset);
                }
                catch
                {
                    return false;
                }
            }) ?? throw new EdgePatchException($"规则 {rule.Id} 的特征无法重新定位。");

            foreach (var edit in matchedSignature.Edits)
            {
                var offset = evaluation.FileOffset.Value + edit.Offset;
                var original = edit.OriginalBytes;
                var patched = edit.PatchedBytes;
                if (!data.AsSpan(offset, original.Length).SequenceEqual(original))
                {
                    throw new EdgePatchException($"规则 {rule.Id} 的原始字节在写入前发生变化。");
                }

                patched.CopyTo(data, offset);
            }
        }
    }

    public static PatchState GetOverallState(IReadOnlyList<RuleEvaluation> evaluations)
    {
        if (evaluations.Count == 0 || evaluations.Any(e => e.State is RuleState.Missing or RuleState.Ambiguous or RuleState.Invalid or RuleState.Mixed))
        {
            return PatchState.Unsupported;
        }

        if (evaluations.All(e => e.State == RuleState.Original))
        {
            return PatchState.Original;
        }

        if (evaluations.All(e => e.State == RuleState.Patched))
        {
            return PatchState.Patched;
        }

        return PatchState.Damaged;
    }
}
