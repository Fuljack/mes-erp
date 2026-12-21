using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Mes.Documents;
using NSubstitute;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;
using Xunit;

namespace Mes.M3;

/// <summary>
/// M3-S2 领域层单测：单据编号生成（T-DOC-02 跨日重置、T-DOC-04 编号不可变前置，L1）。
/// 原子自增由 <see cref="IDocumentSequenceStore"/> 承担，本层只验证周期基准日计算与号码拼装，
/// 因此用替身让取号返回值可控，断言重点是「传入的 periodStart」与「最终编号文本」。
/// </summary>
public class DocumentNumberGeneratorTests
{
    private readonly IRepository<DocumentSequence, Guid> _sequenceRepository =
        Substitute.For<IRepository<DocumentSequence, Guid>>();

    private readonly IDocumentSequenceStore _store = Substitute.For<IDocumentSequenceStore>();
    private readonly IClock _clock = Substitute.For<IClock>();

    public DocumentNumberGeneratorTests()
    {
        _clock.Now.Returns(new DateTime(2026, 12, 21, 10, 0, 0));

        _sequenceRepository
            .GetListAsync(
                Arg.Any<Expression<Func<DocumentSequence, bool>>>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(new List<DocumentSequence>());
    }

    private DocumentNumberGenerator CreateGenerator()
    {
        return new DocumentNumberGenerator(_sequenceRepository, _store, _clock);
    }

    // ---------- T-DOC-02：跨日重置，次日流水从 00001 起 ----------

    [Fact]
    public async Task CrossDay_Should_Restart_Sequence_From_00001()
    {
        var generator = CreateGenerator();
        _store.IncrementAsync(default!, default!, default!, default, default, default)
            .ReturnsForAnyArgs(3L);

        var day1 = await generator.GenerateWorkOrderNoAsync(new DateTime(2026, 12, 21));

        day1.ShouldBe("WO2026122100003");
        await _store.Received(1).IncrementAsync(
            "WorkOrder",
            "WO",
            "yyyyMMdd",
            DocumentResetCycle.Daily,
            new DateTime(2026, 12, 21),
            Arg.Any<CancellationToken>());

        // 次日：周期基准日推进到 12/22，流水由存储层重置后返回 1（此处替身直接返回 1）。
        _store.ClearReceivedCalls();
        _store.IncrementAsync(default!, default!, default!, default, default, default)
            .ReturnsForAnyArgs(1L);

        var day2 = await generator.GenerateWorkOrderNoAsync(new DateTime(2026, 12, 22));

        day2.ShouldBe("WO2026122200001");
        await _store.Received(1).IncrementAsync(
            "WorkOrder",
            "WO",
            "yyyyMMdd",
            DocumentResetCycle.Daily,
            new DateTime(2026, 12, 22),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SameDay_Should_Keep_Incrementing()
    {
        var generator = CreateGenerator();
        var numbers = new Queue<long>(new long[] { 1, 2 });
        _store.IncrementAsync(default!, default!, default!, default, default, default)
            .ReturnsForAnyArgs(_ => numbers.Dequeue());

        var first = await generator.GenerateWorkOrderNoAsync(new DateTime(2026, 12, 21, 8, 0, 0));
        var second = await generator.GenerateWorkOrderNoAsync(new DateTime(2026, 12, 21, 18, 0, 0));

        first.ShouldBe("WO2026122100001");
        second.ShouldBe("WO2026122100002");
    }

    // ---------- 周期基准日计算 ----------

    [Fact]
    public void PeriodStart_Should_Align_To_Reset_Cycle()
    {
        var thursday = new DateTime(2026, 12, 24, 15, 30, 0);

        DocumentNumberGenerator.GetPeriodStart(DocumentResetCycle.Daily, thursday)
            .ShouldBe(new DateTime(2026, 12, 24));
        DocumentNumberGenerator.GetPeriodStart(DocumentResetCycle.Weekly, thursday)
            .ShouldBe(new DateTime(2026, 12, 21)); // 该周三所在周的周一
        DocumentNumberGenerator.GetPeriodStart(DocumentResetCycle.Monthly, thursday)
            .ShouldBe(new DateTime(2026, 12, 1));
        DocumentNumberGenerator.GetPeriodStart(DocumentResetCycle.Yearly, thursday)
            .ShouldBe(new DateTime(2026, 1, 1));
        DocumentNumberGenerator.GetPeriodStart(DocumentResetCycle.Never, thursday)
            .ShouldBeNull();
    }

    // ---------- 号码拼装（A1：前缀 + yyyyMMdd + 5 位流水） ----------

    [Fact]
    public void BuildNumber_Should_Pad_Sequence_To_Five_Digits()
    {
        var day = new DateTime(2026, 12, 21);

        DocumentNumberGenerator.BuildNumber("WO", "yyyyMMdd", day, 1)
            .ShouldBe("WO2026122100001");
        DocumentNumberGenerator.BuildNumber("WO", "yyyyMMdd", day, 42)
            .ShouldBe("WO2026122100042");
        DocumentNumberGenerator.BuildNumber("WO", "yyyyMMdd", day, 99999)
            .ShouldBe("WO2026122199999");
        DocumentNumberGenerator.BuildNumber("WO", "yyyyMMdd", null, 7)
            .ShouldBe("WO00007");
    }

    // ---------- 取号异常包装 ----------

    [Fact]
    public async Task Store_Failure_Should_Be_Wrapped_As_NumberGenerationFailed()
    {
        var generator = CreateGenerator();
        _store.IncrementAsync(default!, default!, default!, default, default, default)
            .ReturnsForAnyArgs<Task<long>>(_ => Task.FromException<long>(new InvalidOperationException("boom")));

        var ex = await Should.ThrowAsync<Volo.Abp.BusinessException>(
            async () => await generator.GenerateWorkOrderNoAsync(new DateTime(2026, 12, 21)));

        ex.Code.ShouldBe(MesDomainErrorCodes.Document.NumberGenerationFailed);
    }

    [Fact]
    public async Task NonPositive_Sequence_Should_Be_Rejected()
    {
        var generator = CreateGenerator();
        _store.IncrementAsync(default!, default!, default!, default, default, default)
            .ReturnsForAnyArgs(0L);

        var ex = await Should.ThrowAsync<Volo.Abp.BusinessException>(
            async () => await generator.GenerateWorkOrderNoAsync(new DateTime(2026, 12, 21)));

        ex.Code.ShouldBe(MesDomainErrorCodes.Document.NumberGenerationFailed);
    }
}
