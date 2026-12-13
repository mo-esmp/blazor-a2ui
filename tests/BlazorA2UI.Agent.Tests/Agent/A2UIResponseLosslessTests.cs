using System.Text;

namespace BlazorA2UI.Tests.Agent;

/// <summary>
/// Tests for <see cref="A2UIResponseStream"/> with <see cref="A2UIResponseParserOptions.Lossless"/> on.
/// </summary>
public sealed class A2UIResponseLosslessTests
{
    /// <summary>
    /// A createSurface message for the basic catalog.
    /// </summary>
    private const string Create = """{"version":"1.0","createSurface":{"surfaceId":"main","catalogId":"https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json"}}""";

    /// <summary>
    /// An updateComponents message that draws a text on the surface of <see cref="Create"/>.
    /// </summary>
    private const string Update = """{"version":"1.0","updateComponents":{"surfaceId":"main","components":[{"id":"root","component":"Text","text":"Hi"}]}}""";

    /// <summary>
    /// The options that turn lossless reading on.
    /// </summary>
    private static readonly A2UIResponseParserOptions s_lossless = new() { Lossless = true };

    /// <summary>
    /// Proves that the whitespace on both sides of a block stays in the text and the block's offset counts it.
    /// </summary>
    [Fact]
    public void Lossless_KeepsSeparatorsAroundABlock()
    {
        // Arrange
        string answer = $"Here are the options.\n\n<a2ui-json>[{Create},{Update}]</a2ui-json>\n\nMy recommendation.";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, "Here are the options.\n\n\n\nMy recommendation.", "0@23:2:ok");
    }

    /// <summary>
    /// Proves that two blocks with only a line break between them are two block parts with their own indexes.
    /// </summary>
    [Fact]
    public void Lossless_AdjacentBlocks_AreSeparateParts()
    {
        // Arrange
        string answer = $"Look:\n<a2ui-json>[{Create}]</a2ui-json>\n<a2ui-json>[{Update}]</a2ui-json>";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, "Look:\n\n", "0@6:1:ok", "1@7:1:ok");
    }

    /// <summary>
    /// Proves that a block that cannot be read fails alone, keeping the messages read before the failure.
    /// </summary>
    [Fact]
    public void Lossless_MalformedSecondBlock_FailsOnlyThatBlock()
    {
        // Arrange
        string answer = $"<a2ui-json>[{Create}]</a2ui-json>\n<a2ui-json>[{Update}, 42]</a2ui-json>\nDone.";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, "\n\nDone.", "0@0:1:ok", "1@1:1:Each item of an A2UI JSON block must be a message object.");
    }

    /// <summary>
    /// Proves that tags inside a Markdown code fence that does not wrap a block are text, fence and all.
    /// </summary>
    /// <param name="open">The fence line that opens the code.</param>
    /// <param name="close">The fence line that closes it.</param>
    [Theory]
    [InlineData("```", "```")]
    [InlineData("~~~", "~~~")]
    [InlineData("```html", "```")]
    [InlineData("````", "````")]
    public void Lossless_TagsInsideACodeFence_StayText(string open, string close)
    {
        // Arrange
        string answer = $"{open}\n<a2ui-json>[{Create}]</a2ui-json>\n{close}";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, answer);
    }

    /// <summary>
    /// Proves that a <c>json</c> fence holding something other than a block is a code fence, and that a block after
    /// its closing fence is read.
    /// </summary>
    [Fact]
    public void Lossless_JsonFenceWithoutATag_IsACodeFence()
    {
        // Arrange
        string code = "```json\n{\"tag\": \"<a2ui-json>\"}\n<a2ui-json>[42]</a2ui-json>\n```\n";
        string answer = $"{code}<a2ui-json>[{Create}]</a2ui-json>";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, code, $"0@{code.Length}:1:ok");
    }

    /// <summary>
    /// Proves that a <c>json</c> fence around a block, and the whitespace joining it to the tags, belong to the block.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="text">The text it should read as.</param>
    /// <param name="offset">The block's offset.</param>
    [Theory]
    [InlineData($"Intro\n```json\n<a2ui-json>[{Create}]</a2ui-json>\n```\nBye", "Intro\n\nBye", 6)]
    [InlineData($"Intro\n```JSON  \n\n<a2ui-json>\n```json\n[{Create}]\n```\n</a2ui-json>\n\n````  \nBye", "Intro\n\nBye", 6)]
    [InlineData($"Intro\n   ~~~json\n<a2ui-json>[{Create}]</a2ui-json>~~~\nBye", "Intro\n   \nBye", 9)]
    public void Lossless_JsonFenceAroundABlock_BelongsToTheBlock(string answer, string text, int offset)
    {
        // Arrange
        string block = $"0@{offset}:1:ok";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, text, block);
    }

    /// <summary>
    /// Proves that a <c>json</c> fence followed by an open tag wraps the block for good: without a closing fence after
    /// the block, the opening fence line is still dropped and what follows the close tag is ordinary text.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="text">The text it should read as.</param>
    /// <param name="blocks">The blocks it should read as.</param>
    [Theory]
    [InlineData($"```json\n<a2ui-json>[{Create}]</a2ui-json>\nBye", "\nBye", "0@0:1:ok")]
    [InlineData($"```json\n<a2ui-json>[{Create}]</a2ui-json>\n", "\n", "0@0:1:ok")]
    [InlineData($"```json\n<a2ui-json>[{Create}]</a2ui-json>\n~~~\nBye", "\n~~~\nBye", "0@0:1:ok")]
    [InlineData($"```json\n<a2ui-json>[{Create}]</a2ui-json>\nBye\n<a2ui-json>[{Update}]</a2ui-json>", "\nBye\n", "0@0:1:ok", "1@5:1:ok")]
    public void Lossless_JsonFenceWithoutClosingFence_StillWrapsTheBlock(string answer, string text, params string[] blocks)
    {
        // Arrange
        string[] expected = blocks;

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, text, expected);
    }

    /// <summary>
    /// Proves that a block left open inside a <c>json</c> fence when the answer ends is a block part with the not-closed
    /// error, and that the fence line is not text.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="text">The text it should read as.</param>
    /// <param name="block">The block it should read as.</param>
    [Theory]
    [InlineData($"```json\n<a2ui-json>[{Create}", "", "0@0:1:The block was not closed.")]
    [InlineData($"Intro\n```json\n\n<a2ui-json>[{Create},{{\"deleteSurface\":", "Intro\n", "0@6:1:The block was not closed.")]
    public void Lossless_UnclosedBlockInAJsonFence_IsAnErrorPart(string answer, string text, string block)
    {
        // Arrange
        string[] expected = [block];

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, text, expected);
    }

    /// <summary>
    /// Proves that an open tag that does not begin a line, such as one in an inline code span or mid-sentence, is
    /// text, so it cannot swallow the rest of the answer.
    /// </summary>
    /// <param name="answer">The answer.</param>
    [Theory]
    [InlineData("Use the `<a2ui-json>` tag to draw a card.\nThen say more.")]
    [InlineData($"Here: <a2ui-json>[{Create}]</a2ui-json> and more.")]
    [InlineData($"    <a2ui-json>[{Create}]</a2ui-json>")]
    public void Lossless_TagMidLine_StaysText(string answer)
    {
        // Arrange
        string text = answer;

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, text);
    }

    /// <summary>
    /// Proves that Markdown lists and pipe tables around a block reach the text exactly as written.
    /// </summary>
    [Fact]
    public void Lossless_ListsAndTables_AreUntouched()
    {
        // Arrange
        string before = "Options:\n\n- one\n- two\n  - nested\n1. first\n\n";
        string after = "\n\n| a | b |\n|---|:-:|\n| 1 | `2` |\n";
        string answer = $"{before}   <a2ui-json>[{Create}]</a2ui-json>{after}";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, before + "   " + after, $"0@{before.Length + 3}:1:ok");
    }

    /// <summary>
    /// Proves that a block's offset counts UTF-16 code units, through right-to-left text and an emoji.
    /// </summary>
    [Fact]
    public void Lossless_RightToLeft_OffsetsCountUtf16Units()
    {
        // Arrange
        string prefix = "این گزینه‌ها را ببینید 👋\n";
        string answer = $"{prefix}<a2ui-json>[{Create}]</a2ui-json>\nپایان";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, prefix + "\nپایان", $"0@{prefix.Length}:1:ok");
    }

    /// <summary>
    /// Proves that a block still open when the answer ends is a block part with an error, after its complete messages.
    /// </summary>
    [Fact]
    public void Lossless_UnclosedBlockAtComplete_IsAnErrorPart()
    {
        // Arrange
        string answer = $"Text\n<a2ui-json>[{Create},{{\"deleteSurface\":";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, "Text\n", "0@5:1:The block was not closed.");
    }

    /// <summary>
    /// Proves that a block longer than the limit is a block part with an error, and the text after it is kept.
    /// </summary>
    [Fact]
    public void Lossless_OversizedBlock_IsAnErrorPart()
    {
        // Arrange
        string answer = $"<a2ui-json>[{Create},{Update}]</a2ui-json>\nafter";
        A2UIResponseParserOptions options = new() { Lossless = true, MaxBlockLength = 100 };

        // Act
        List<A2UIResponsePart> parts = Stream([answer], options);

        // Assert
        parts.Count.ShouldBe(2);
        A2UIBlockPart block = parts[0].ShouldBeOfType<A2UIBlockPart>();
        block.Error.ShouldBe("The A2UI JSON block is longer than 100 characters.");
        block.Messages.ShouldBeEmpty();
        parts[1].ShouldBe(new A2UITextPart("\nafter"));
    }

    /// <summary>
    /// Proves that <see cref="A2UIResponseParser.Parse"/> in lossless mode joins the text between blocks and returns
    /// the blocks' messages in order.
    /// </summary>
    [Fact]
    public void Lossless_Parse_ReturnsTextAndBlocks()
    {
        // Arrange
        string answer = $"Hi\n<a2ui-json>[{Create},{Update}]</a2ui-json>\nBye";

        // Act
        IReadOnlyList<A2UIResponsePart> parts = A2UIResponseParser.Parse(answer, s_lossless);

        // Assert
        parts.Count.ShouldBe(3);
        parts[0].ShouldBe(new A2UITextPart("Hi\n"));
        A2UIBlockPart block = parts[1].ShouldBeOfType<A2UIBlockPart>();
        block.Index.ShouldBe(0);
        block.Offset.ShouldBe(3);
        block.Error.ShouldBeNull();
        block.Messages.Select(m => m.ToJsonString()).ShouldBe([Create, Update]);
        parts[2].ShouldBe(new A2UITextPart("\nBye"));
    }

    /// <summary>
    /// Proves that the forgiving parser's test answers read the same in lossless mode however they are split.
    /// </summary>
    /// <param name="answer">The answer.</param>
    [Theory]
    [MemberData(nameof(A2UIResponseParserTests.Answers), MemberType = typeof(A2UIResponseParserTests))]
    public void Lossless_AnyChunking_ReadsLikeWholeAnswer(string answer)
    {
        // Arrange
        Reading whole = Read([answer]);

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, whole.Text, whole.Blocks);
    }

    /// <summary>
    /// Proves that with lossless reading off, an answer reads exactly as before.
    /// </summary>
    [Fact]
    public void Lossless_Off_BehavesAsBefore()
    {
        // Arrange
        string answer = $"Here you go:\n<a2ui-json>\n[{Create},{Update}]\n</a2ui-json>\nAnything else?";

        // Act
        IReadOnlyList<A2UIResponsePart> parts = A2UIResponseParser.Parse(answer, new A2UIResponseParserOptions { Lossless = false });

        // Assert
        parts.ShouldBe(
            [
                new A2UITextPart("Here you go:"),
                parts[1],
                parts[2],
                new A2UITextPart("Anything else?"),
            ]);
        parts[1].ShouldBeOfType<A2UIMessagePart>().Message.ToJsonString().ShouldBe(Create);
        parts[2].ShouldBeOfType<A2UIMessagePart>().Message.ToJsonString().ShouldBe(Update);
        new A2UIResponseParserOptions().Lossless.ShouldBeFalse();
    }

    /// <summary>
    /// Reads an answer split in two at every boundary, and one character at a time.
    /// </summary>
    /// <returns>One reading per way of splitting.</returns>
    /// <param name="answer">The answer.</param>
    private static List<Reading> ReadEverySplit(string answer)
    {
        List<Reading> readings = [];
        for (int k = 1; k <= answer.Length; k++)
        {
            readings.Add(Read([answer[..k], answer[k..]]) with { Split = $"split at {k}" });
        }

        readings.Add(Read(answer.Select(c => c.ToString())) with { Split = "one character at a time" });
        return readings;
    }

    /// <summary>
    /// Asserts that every reading has the expected text and blocks.
    /// </summary>
    /// <param name="readings">The readings.</param>
    /// <param name="text">The expected text.</param>
    /// <param name="blocks">The expected blocks, as <see cref="Describe"/> writes them.</param>
    private static void ShouldAllRead(List<Reading> readings, string text, params string[] blocks)
    {
        foreach (Reading reading in readings)
        {
            reading.Text.ShouldBe(text, reading.Split);
            reading.Blocks.ShouldBe(blocks, reading.Split);
        }
    }

    /// <summary>
    /// Reads an answer from chunks in lossless mode and joins its text.
    /// </summary>
    /// <exception cref="InvalidOperationException">A part other than text or a block was returned.</exception>
    /// <returns>The text and the blocks.</returns>
    /// <param name="chunks">The chunks.</param>
    private static Reading Read(IEnumerable<string> chunks)
    {
        StringBuilder text = new();
        List<string> blocks = [];
        foreach (A2UIResponsePart part in Stream(chunks, s_lossless))
        {
            switch (part)
            {
                case A2UITextPart piece:
                    piece.Text.ShouldNotBeEmpty();
                    text.Append(piece.Text);
                    break;
                case A2UIBlockPart block:
                    blocks.Add(Describe(block));
                    break;
                default:
                    throw new InvalidOperationException($"Lossless reading returned a {part.GetType().Name}.");
            }
        }

        return new Reading(string.Empty, text.ToString(), [.. blocks]);
    }

    /// <summary>
    /// Describes a block as its index, offset, message count and error, or <c>ok</c> when it has none.
    /// </summary>
    /// <param name="block">The block.</param>
    private static string Describe(A2UIBlockPart block) =>
        $"{block.Index}@{block.Offset}:{block.Messages.Count}:{block.Error ?? "ok"}";

    /// <summary>
    /// Reads an answer from chunks with a new stream.
    /// </summary>
    /// <returns>The parts in order.</returns>
    /// <param name="chunks">The chunks.</param>
    /// <param name="options">The options.</param>
    private static List<A2UIResponsePart> Stream(IEnumerable<string> chunks, A2UIResponseParserOptions options)
    {
        A2UIResponseStream stream = new(options);
        List<A2UIResponsePart> parts = [];
        foreach (string chunk in chunks)
        {
            parts.AddRange(stream.Append(chunk));
        }

        parts.AddRange(stream.Complete());
        return parts;
    }

    /// <summary>
    /// What one way of splitting an answer read.
    /// </summary>
    /// <param name="Split">How the answer was split.</param>
    /// <param name="Text">The text, joined.</param>
    /// <param name="Blocks">The blocks, as <see cref="Describe"/> writes them.</param>
    private sealed record Reading(string Split, string Text, string[] Blocks);
}
