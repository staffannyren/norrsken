namespace Tests;

public class ReactiveTests
{
    [Fact]
    public void An_effect_runs_once_when_two_memos_share_a_source()
    {
        var number = Signal(1);
        var doubled = Memo(() => number.Value * 2);
        var tripled = Memo(() => number.Value * 3);
        var seen = new List<int>();
        Effect(() => seen.Add(doubled.Value + tripled.Value));

        number.Value = 2;

        Assert.Equal([5, 10], seen);
    }

    [Fact]
    public void A_memo_with_the_same_result_stops_the_change()
    {
        var number = Signal(1);
        var isEven = Memo(() => number.Value % 2 == 0);
        var runs = 0;
        Effect(() => { _ = isEven.Value; runs++; });

        number.Value = 3;
        Assert.Equal(1, runs);

        number.Value = 4;
        Assert.Equal(2, runs);
    }

    [Fact]
    public void An_effect_forgets_signals_it_no_longer_reads()
    {
        var useFirst = Signal(true);
        var first = Signal("a");
        var runs = 0;
        Effect(() => { _ = useFirst.Value ? first.Value : ""; runs++; });
        useFirst.Value = false;

        first.Value = "b";

        Assert.Equal(2, runs);
    }

    [Fact]
    public void A_batch_runs_an_effect_once()
    {
        var first = Signal(1);
        var second = Signal(1);
        var seen = new List<int>();
        Effect(() => seen.Add(first.Value + second.Value));

        Batch(() => { first.Value = 2; second.Value = 2; });

        Assert.Equal([2, 4], seen);
    }
}
