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
        string block = $"0@{offset}:1:ok:wrapped";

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
    [InlineData($"```json\n<a2ui-json>[{Create}]</a2ui-json>\nBye", "\nBye", "0@0:1:ok:wrapped")]
    [InlineData($"```json\n<a2ui-json>[{Create}]</a2ui-json>\n", "\n", "0@0:1:ok:wrapped")]
    [InlineData($"```json\n<a2ui-json>[{Create}]</a2ui-json>\n~~~\nBye", "\n~~~\nBye", "0@0:1:ok:wrapped")]
    [InlineData($"```json\n<a2ui-json>[{Create}]</a2ui-json>\nBye\n<a2ui-json>[{Update}]</a2ui-json>", "\nBye\n", "0@0:1:ok:wrapped", "1@5:1:ok")]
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
    [InlineData($"```json\n<a2ui-json>[{Create}", "", "0@0:1:The block was not closed.:wrapped")]
    [InlineData($"Intro\n```json\n\n<a2ui-json>[{Create},{{\"deleteSurface\":", "Intro\n", "0@6:1:The block was not closed.:wrapped")]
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
        string source = $"<a2ui-json>[{Create},{Update}]</a2ui-json>";
        string answer = $"{source}\nafter";
        A2UIResponseParserOptions options = new() { Lossless = true, MaxBlockLength = 100 };

        // Act
        List<Reading> readings = ReadEverySplit(answer, options);

        // Assert
        ShouldAllRead(readings, "\nafter", "0@0:0:The A2UI JSON block is longer than 100 characters.");
        readings.ShouldAllBe(r => r.Sources.Single() == source);
    }

    /// <summary>
    /// Proves that a close tag inside a string of an oversized block does not end the block, so none of its JSON
    /// reaches the text, in lossless mode and in forgiving mode.
    /// </summary>
    [Fact]
    public void Lossless_OversizedBlockWithCloseTagInAString_SkipsToItsOwnCloseTag()
    {
        // Arrange
        string answer = """<a2ui-json>[{"createSurface":{"surfaceId":"abcdef</a2ui-json>more"}}]</a2ui-json>""";
        A2UIResponseParserOptions options = new() { Lossless = true, MaxBlockLength = 32 };

        // Act
        List<Reading> readings = ReadEverySplit(answer, options);
        IReadOnlyList<A2UIResponsePart> forgiving = A2UIResponseParser.Parse(answer, new A2UIResponseParserOptions { MaxBlockLength = 32 });

        // Assert
        ShouldAllRead(readings, string.Empty, "0@0:0:The A2UI JSON block is longer than 32 characters.");
        readings.ShouldAllBe(r => r.Sources.Single() == answer);
        forgiving.ShouldBe([new A2UIErrorPart("The A2UI JSON block is longer than 32 characters.")]);
    }

    /// <summary>
    /// Proves that a block that never closes keeps no more of the answer than the answer limit: the answer is read up
    /// to the limit, the block is returned with the not-closed error and its source up to there, one error says the
    /// rest was not read, and later chunks return nothing.
    /// </summary>
    /// <param name="oneAtATime">Whether the answer is fed one character at a time rather than in one chunk.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Lossless_AnswerPastTheLimit_StopsAtTheLimit(bool oneAtATime)
    {
        // Arrange
        string answer = "Hi\n<a2ui-json>" + new string('x', 8_192);
        A2UIResponseParserOptions options = new() { Lossless = true, MaxBlockLength = 32, MaxAnswerLength = 1_000 };
        A2UIResponseStream stream = new(options);
        List<A2UIResponsePart> parts = [];

        // Act
        foreach (string chunk in oneAtATime ? answer.Select(c => c.ToString()) : [answer])
        {
            parts.AddRange(stream.Append(chunk));
        }

        IReadOnlyList<A2UIResponsePart> later = stream.Append("more");
        IReadOnlyList<A2UIResponsePart> completed = stream.Complete();

        // Assert
        string.Concat(parts.OfType<A2UITextPart>().Select(p => p.Text)).ShouldBe("Hi\n");
        A2UIBlockPart block = parts.OfType<A2UIBlockPart>().Single();
        block.Offset.ShouldBe(3);
        block.Error.ShouldBe("The block was not closed.");
        block.Source.ShouldBe(answer[3..1_000]);
        parts[^2].ShouldBeSameAs(block);
        parts[^1].ShouldBe(new A2UIErrorPart("The answer is longer than 1000 characters; the rest of it was not read."));
        later.ShouldBeEmpty();
        completed.ShouldBeEmpty();
    }

    /// <summary>
    /// Proves that text past the answer limit is not returned, and the text within it is returned exactly.
    /// </summary>
    [Fact]
    public void Lossless_TextPastTheLimit_IsCutAtTheLimit()
    {
        // Arrange
        string answer = new('a', 50);
        A2UIResponseParserOptions options = new() { Lossless = true, MaxAnswerLength = 20 };

        // Act
        IReadOnlyList<A2UIResponsePart> parts = A2UIResponseParser.Parse(answer, options);

        // Assert
        parts.ShouldBe([new A2UITextPart(new string('a', 20)), new A2UIErrorPart("The answer is longer than 20 characters; the rest of it was not read.")]);
    }

    /// <summary>
    /// Proves that an open tag inside a code span that runs across lines is text, and that a blank line or an escaped
    /// backtick leaves no code span open.
    /// </summary>
    /// <param name="before">The text before the line with the tag.</param>
    /// <param name="after">The text after the tag's line.</param>
    /// <param name="inSpan">Whether the tag is inside a code span.</param>
    [Theory]
    [InlineData("See `example\n", "\nend`.", true)]
    [InlineData("See ``a ` example\n", "\nend``.", true)]
    [InlineData("See `example\r\n", "\r\nend`.", true)]
    [InlineData("A stray ` here.\n\n", "\nBye", false)]
    [InlineData("A stray ` here.\r\n  \r\n", "\nBye", false)]
    [InlineData("An escaped \\` here.\n", "\nBye", false)]
    [InlineData("Closed `code` here.\n", "\nBye", false)]
    public void Lossless_TagInAMultilineCodeSpan_StaysText(string before, string after, bool inSpan)
    {
        // Arrange
        string block = $"<a2ui-json>[{Create}]</a2ui-json>";
        string answer = before + block + after;

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        if (inSpan)
        {
            ShouldAllRead(readings, answer);
        }
        else
        {
            ShouldAllRead(readings, before + after, $"0@{before.Length}:1:ok");
        }
    }

    /// <summary>
    /// Proves that a code fence that opens a list item is a code fence, closed by its indented closing fence, so only
    /// the block after the list is read.
    /// </summary>
    /// <param name="marker">The list item's marker.</param>
    [Theory]
    [InlineData("- ")]
    [InlineData("* ")]
    [InlineData("1. ")]
    [InlineData("10)  ")]
    public void Lossless_CodeFenceInAListItem_IsACodeFence(string marker)
    {
        // Arrange
        string indent = new(' ', marker.Length);
        string code = $"{marker}```html\n{indent}<a2ui-json>[{Create}]</a2ui-json>\n{indent}```\n\n";
        string answer = $"{code}<a2ui-json>[{Update}]</a2ui-json>";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, code, $"0@{code.Length}:1:ok");
    }

    /// <summary>
    /// Proves that a line indented less than the list item that holds a code fence ends the fence, so a block on it is
    /// read, and that a list item that does not start with a fence changes nothing.
    /// </summary>
    [Fact]
    public void Lossless_LineOutsideTheListItem_EndsItsCodeFence()
    {
        // Arrange
        string before = $"- item\n- ```\n  code\n";
        string answer = $"{before}<a2ui-json>[{Create}]</a2ui-json>\nBye";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, before + "\nBye", $"0@{before.Length}:1:ok");
    }

    /// <summary>
    /// Proves that a block that starts with a backtick but no fence line fails at its own close tag, keeping the text
    /// and the block after it, in lossless mode and in forgiving mode.
    /// </summary>
    [Fact]
    public void Lossless_BlockStartingWithABacktick_FailsAtItsOwnCloseTag()
    {
        // Arrange
        string answer = $"<a2ui-json>`bad</a2ui-json>\nAfter\n<a2ui-json>[{Create}]</a2ui-json>";
        const string Error = "An A2UI JSON block must hold a JSON array of messages.";

        // Act
        List<Reading> readings = ReadEverySplit(answer);
        IReadOnlyList<A2UIResponsePart> forgiving = A2UIResponseParser.Parse(answer);

        // Assert
        ShouldAllRead(readings, "\nAfter\n", $"0@0:0:{Error}", "1@7:1:ok");
        forgiving.Count.ShouldBe(3);
        forgiving[0].ShouldBe(new A2UIErrorPart(Error));
        forgiving[1].ShouldBe(new A2UITextPart("After"));
        forgiving[2].ShouldBeOfType<A2UIMessagePart>();
    }

    /// <summary>
    /// Proves that a block whose JSON lost its closers at the end reads as one whole message at every split, and that
    /// its source is what the model wrote.
    /// </summary>
    [Fact]
    public void Lossless_LostClosersAtTheEnd_ReadAtEverySplit()
    {
        // Arrange
        const string Block = """<a2ui-json>[{"version":"1.0","updateComponents":{"surfaceId":"main","components":[{"id":"root","component":"ChoicePicker","options":[{"label":"A","value":"a"}]}}]</a2ui-json>""";
        string answer = $"Intro\n{Block}\nBye";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, "Intro\n\nBye", "0@6:1:ok");
        readings.ShouldAllBe(reading => reading.Sources.Single() == Block);
    }

    /// <summary>
    /// Proves that a block holding one message object whose JSON lost closers reads as one whole message at every
    /// split, and that its source is what the model wrote.
    /// </summary>
    [Fact]
    public void Lossless_ObjectBlockLostClosers_ReadAtEverySplit()
    {
        // Arrange
        const string Block = """<a2ui-json>{"version":"1.0","updateComponents":{"surfaceId":"main","components":[{"id":"root","component":"ChoicePicker","options":[{"label":"A","value":"a"}]}}}</a2ui-json>""";
        string answer = $"Intro\n{Block}\nBye";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, "Intro\n\nBye", "0@6:1:ok");
        readings.ShouldAllBe(reading => reading.Sources.Single() == Block);
    }

    /// <summary>
    /// Proves that a fence line inside a block, before its JSON, is skipped, and that a close tag on that line ends the
    /// empty block.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="text">The text it should read as.</param>
    /// <param name="blocks">The blocks it should read as.</param>
    [Theory]
    [InlineData($"<a2ui-json>```json\r[{Create}]\n```</a2ui-json>\nBye", "\nBye", "0@0:1:ok")]
    [InlineData("<a2ui-json>```json</a2ui-json>\nBye", "\nBye", "0@0:0:An A2UI JSON block is empty. Put a JSON array of messages in it.")]
    public void Lossless_FenceLineInsideABlock_IsSkipped(string answer, string text, params string[] blocks)
    {
        // Arrange
        string[] expected = blocks;

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, text, expected);
    }

    /// <summary>
    /// Proves that a lone carriage return ends a line as a line feed does, for blocks and for code fences.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="text">The text it should read as.</param>
    /// <param name="blocks">The blocks it should read as.</param>
    [Theory]
    [InlineData("Intro\r<a2ui-json>[]</a2ui-json>\rBye", "Intro\r\rBye", "0@6:0:ok")]
    [InlineData($"Intro\r```\r<a2ui-json>[{Create}]</a2ui-json>\r```\rBye", $"Intro\r```\r<a2ui-json>[{Create}]</a2ui-json>\r```\rBye")]
    [InlineData($"Intro\r```json\r<a2ui-json>[{Create}]</a2ui-json>\r```\rBye", "Intro\r\rBye", "0@6:1:ok:wrapped")]
    [InlineData($"Intro\n\r<a2ui-json>[{Create}]</a2ui-json>", "Intro\n\r", "0@7:1:ok")]
    public void Lossless_LoneCarriageReturn_EndsALine(string answer, string text, params string[] blocks)
    {
        // Arrange
        string[] expected = blocks;

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, text, expected);
    }

    /// <summary>
    /// Proves that a block's source is exactly what was taken out of the text: the tags and JSON of a bare block, and
    /// the fence lines and joining whitespace of a wrapped one, but not a closing fence's line break.
    /// </summary>
    /// <param name="before">The text before the block.</param>
    /// <param name="source">The block's source.</param>
    /// <param name="after">The text after the block.</param>
    [Theory]
    [InlineData("Hi\n", $"<a2ui-json>[{Create}]</a2ui-json>", "\nBye")]
    [InlineData("Hi\n", $"<a2ui-json >\n[{Create}]\n</a2ui-json >", "")]
    [InlineData("Hi\n", $"```json\n<a2ui-json>[{Create}]</a2ui-json>\n```", "\nBye")]
    [InlineData("Hi\n", $"~~~~JSON \n\n  <a2ui-json>[{Create}]</a2ui-json> \n\n~~~~~ \t", "\nBye")]
    [InlineData("Hi\n", $"```json\n<a2ui-json>[{Create}]</a2ui-json>", "\nBye")]
    [InlineData("Hi\n", $"```json\n<a2ui-json>[{Create}", "")]
    public void Lossless_BlockSource_IsWhatWasTakenOut(string before, string source, string after)
    {
        // Arrange
        string answer = before + source + after;

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        foreach (Reading reading in readings)
        {
            reading.Text.ShouldBe(before + after, reading.Split);
            reading.Sources.ShouldBe([source], reading.Split);
        }
    }

    /// <summary>
    /// Proves that an answer with Windows line breaks reads like one with Unix line breaks: a bare block, a block in a
    /// <c>json</c> fence whose closing fence ends at a carriage return, and tags in a bare fence.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="text">The text it should read as.</param>
    /// <param name="blocks">The blocks it should read as.</param>
    [Theory]
    [InlineData($"Intro\r\n\r\n<a2ui-json>[{Create}]</a2ui-json>\r\n\r\nBye", "Intro\r\n\r\n\r\n\r\nBye", "0@9:1:ok")]
    [InlineData($"Intro\r\n```json\r\n<a2ui-json>[{Create}]</a2ui-json>\r\n```\r\nBye", "Intro\r\n\r\nBye", "0@7:1:ok:wrapped")]
    [InlineData($"Intro\r\n```\r\n<a2ui-json>[{Create}]</a2ui-json>\r\n```\r\n<a2ui-json>[{Update}]</a2ui-json>", $"Intro\r\n```\r\n<a2ui-json>[{Create}]</a2ui-json>\r\n```\r\n", "0@176:1:ok")]
    public void Lossless_CrLfLineBreaks_ReadLikeLf(string answer, string text, params string[] blocks)
    {
        // Arrange
        string[] expected = blocks;

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, text, expected);
    }

    /// <summary>
    /// Proves that a fence line longer than the stream holds back is decided from its first characters at every split:
    /// a long info string or a long run of backticks still opens and closes a code fence, and a <c>json</c> fence line
    /// padded past the limit is an ordinary code fence rather than a block's wrapper.
    /// </summary>
    /// <param name="open">The fence line that opens the code.</param>
    /// <param name="close">The fence line that closes it.</param>
    [Theory]
    [InlineData("```", "```")]
    [InlineData("~~~", "~~~")]
    [InlineData("long-info", "```")]
    [InlineData("long-backticks", "long-backticks")]
    [InlineData("long-json", "```")]
    public void Lossless_LongFenceLine_IsReadAtEverySplit(string open, string close)
    {
        // Arrange
        string backticks = new('`', 300);
        string Line(string name) => name switch
        {
            "long-info" => "```" + new string('x', 300),
            "long-backticks" => backticks,
            "long-json" => "```json" + new string(' ', 300),
            _ => name,
        };
        string code = $"{Line(open)}\n<a2ui-json>[{Create}]</a2ui-json>\n{Line(close)}\nAfter\n";
        string answer = $"{code}<a2ui-json>[{Update}]</a2ui-json>";

        // Act
        List<Reading> readings = ReadEverySplit(answer);

        // Assert
        ShouldAllRead(readings, code, $"0@{code.Length}:1:ok");
    }

    /// <summary>
    /// Proves that the whitespace joining a <c>json</c> fence line to its open tag, and a wrapped block's close tag to
    /// its closing fence, is read at every split: below the limit the fence wraps the block, at the limit it does not.
    /// </summary>
    /// <param name="gap">How many spaces stand in the gap.</param>
    /// <param name="wraps">Whether the fence should wrap the block.</param>
    [Theory]
    [InlineData(200, true)]
    [InlineData(300, false)]
    public void Lossless_LongWhitespaceAroundAWrappedBlock_IsReadAtEverySplit(int gap, bool wraps)
    {
        // Arrange
        string spaces = new(' ', gap);
        string before = $"```json\n{spaces}<a2ui-json>[{Create}]</a2ui-json>\n```";
        string after = $"```json\n<a2ui-json>[{Create}]</a2ui-json>{spaces}\n```";
        string beforeAnswer = $"{before}\nBye";
        string afterAnswer = $"{after}\nBye";

        // Act
        List<Reading> beforeReadings = ReadEverySplit(beforeAnswer);
        List<Reading> afterReadings = ReadEverySplit(afterAnswer);

        // Assert
        if (wraps)
        {
            ShouldAllRead(beforeReadings, "\nBye", "0@0:1:ok:wrapped");
            ShouldAllRead(afterReadings, "\nBye", "0@0:1:ok:wrapped");
        }
        else
        {
            ShouldAllRead(beforeReadings, beforeAnswer);
            ShouldAllRead(afterReadings, $"{spaces}\n```\nBye", "0@0:1:ok:wrapped");
        }
    }

    /// <summary>
    /// Proves that the text a stream holds back stays bounded however long a run it may not yet decide on grows, fed
    /// one character at a time, and that the answer still reads in full.
    /// </summary>
    /// <param name="start">The text before the run.</param>
    /// <param name="run">The character the run repeats.</param>
    [Theory]
    [InlineData("", '`')]
    [InlineData("```", 'x')]
    [InlineData("```json", ' ')]
    [InlineData("```json\n", ' ')]
    [InlineData("```json\n", '\n')]
    [InlineData($"```json\n<a2ui-json>[{Create}]</a2ui-json>", ' ')]
    public void Lossless_LongUndecidedRun_HoldsBoundedText(string start, char run)
    {
        // Arrange
        string answer = start + new string(run, 50_000) + "\nBye";
        A2UIResponseStream stream = new(s_lossless);
        List<A2UIResponsePart> parts = [];
        int fed = 0;
        int accounted = 0;
        int mostHeld = 0;

        // Act
        foreach (char c in answer)
        {
            IReadOnlyList<A2UIResponsePart> read = stream.Append(c.ToString());
            parts.AddRange(read);
            fed++;
            accounted += Accounted(read);
            mostHeld = Math.Max(mostHeld, fed - accounted);
        }

        parts.AddRange(stream.Complete());

        // Assert
        mostHeld.ShouldBeLessThan(1_024);
        Restore(string.Concat(parts.OfType<A2UITextPart>().Select(p => p.Text)), [.. parts.OfType<A2UIBlockPart>()]).ShouldBe(answer);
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
    /// Reads an answer split in two at every boundary, and one character at a time, and asserts for each that putting
    /// every block's source back at its offset gives the answer.
    /// </summary>
    /// <returns>One reading per way of splitting.</returns>
    /// <param name="answer">The answer.</param>
    /// <param name="options">The options, or null for lossless reading with the defaults.</param>
    private static List<Reading> ReadEverySplit(string answer, A2UIResponseParserOptions? options = null)
    {
        List<Reading> readings = [];
        for (int k = 1; k <= answer.Length; k++)
        {
            readings.Add(Read([answer[..k], answer[k..]], options) with { Split = $"split at {k}" });
        }

        readings.Add(Read(answer.Select(c => c.ToString()), options) with { Split = "one character at a time" });
        foreach (Reading reading in readings)
        {
            reading.Restored.ShouldBe(answer, reading.Split);
        }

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
    /// Reads an answer from chunks in lossless mode, joins its text and puts every block's source back.
    /// </summary>
    /// <exception cref="InvalidOperationException">A part other than text or a block was returned.</exception>
    /// <returns>The text, the blocks, their sources and the answer rebuilt from them.</returns>
    /// <param name="chunks">The chunks.</param>
    /// <param name="options">The options, or null for lossless reading with the defaults.</param>
    private static Reading Read(IEnumerable<string> chunks, A2UIResponseParserOptions? options = null)
    {
        StringBuilder text = new();
        List<A2UIBlockPart> blocks = [];
        foreach (A2UIResponsePart part in Stream(chunks, options ?? s_lossless))
        {
            switch (part)
            {
                case A2UITextPart piece:
                    piece.Text.ShouldNotBeEmpty();
                    text.Append(piece.Text);
                    break;
                case A2UIBlockPart block:
                    blocks.Add(block);
                    break;
                default:
                    throw new InvalidOperationException($"Lossless reading returned a {part.GetType().Name}.");
            }
        }

        return new Reading(
            string.Empty,
            text.ToString(),
            [.. blocks.Select(Describe)],
            [.. blocks.Select(b => b.Source)],
            Restore(text.ToString(), blocks));
    }

    /// <summary>
    /// Puts each block's source into the text at its offset, in order, counting the sources already put in.
    /// </summary>
    /// <returns>The text with every source back in place.</returns>
    /// <param name="text">The text.</param>
    /// <param name="blocks">The blocks, in order.</param>
    private static string Restore(string text, List<A2UIBlockPart> blocks)
    {
        StringBuilder restored = new(text);
        int inserted = 0;
        foreach (A2UIBlockPart block in blocks)
        {
            restored.Insert(block.Offset + inserted, block.Source);
            inserted += block.Source.Length;
        }

        return restored.ToString();
    }

    /// <summary>
    /// Describes a block as its index, offset, message count and error, or <c>ok</c> when it has none, followed by
    /// <c>:wrapped</c> when a <c>json</c> fence wrapped it.
    /// </summary>
    /// <param name="block">The block.</param>
    private static string Describe(A2UIBlockPart block) =>
        $"{block.Index}@{block.Offset}:{block.Messages.Count}:{block.Error ?? "ok"}{(block.Wrapped ? ":wrapped" : string.Empty)}";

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
    /// Counts the characters of the answer a stream has accounted for: its text and its blocks' sources.
    /// </summary>
    /// <returns>That count.</returns>
    /// <param name="parts">The parts the stream returned.</param>
    private static int Accounted(IReadOnlyList<A2UIResponsePart> parts)
    {
        int count = 0;
        foreach (A2UIResponsePart part in parts)
        {
            count += part switch
            {
                A2UITextPart piece => piece.Text.Length,
                A2UIBlockPart block => block.Source.Length,
                _ => 0,
            };
        }

        return count;
    }

    /// <summary>
    /// What one way of splitting an answer read.
    /// </summary>
    /// <param name="Split">How the answer was split.</param>
    /// <param name="Text">The text, joined.</param>
    /// <param name="Blocks">The blocks, as <see cref="Describe"/> writes them.</param>
    /// <param name="Sources">The blocks' sources, in order.</param>
    /// <param name="Restored">The text with every block's source put back at its offset.</param>
    private sealed record Reading(string Split, string Text, string[] Blocks, string[] Sources, string Restored);
}
