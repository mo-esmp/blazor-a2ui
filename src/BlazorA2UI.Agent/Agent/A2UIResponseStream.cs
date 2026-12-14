using System.Text;
using BlazorA2UI.Evaluation;

namespace BlazorA2UI.Agent;

/// <summary>
/// Reads a model's answer as it streams, chunk by chunk, into text and A2UI messages.
/// </summary>
/// <remarks>
/// <para>
/// Text is returned as it arrives, except for the few characters at the end of a chunk that could start a tag or a
/// Markdown fence. Each message in a block is returned as soon as its JSON object closes, so the renderer can draw the
/// UI while the rest of the answer streams. Each chunk is read once.
/// </para>
/// <para>
/// It forgives the same mistakes as <see cref="A2UIResponseParser"/> and never throws for the model's text. A block or
/// message it cannot read becomes an <see cref="A2UIErrorPart"/>, and the rest of that block is skipped. The instance
/// is for one answer and is not safe for concurrent use.
/// </para>
/// <para>
/// With <see cref="A2UIResponseParserOptions.Lossless"/> on, text is returned exactly as written and each block as one
/// <see cref="A2UIBlockPart"/> once it closes, with its offset into that text; the options property says where a block
/// may open and how a Markdown fence around it is read.
/// </para>
/// </remarks>
public sealed class A2UIResponseStream
{
    /// <summary>
    /// The start of an open tag, without its closing <c>&gt;</c>.
    /// </summary>
    private const string OpenTagStart = "<a2ui-json";

    /// <summary>
    /// The start of a close tag, without its closing <c>&gt;</c>.
    /// </summary>
    private const string CloseTagStart = "</a2ui-json";

    /// <summary>
    /// The longest open tag with attributes that is held back while it may still be arriving.
    /// </summary>
    private const int MaxOpenTagLength = 256;

    /// <summary>
    /// In lossless mode, the most characters of each run of text held back while it may still belong to a block's
    /// <c>json</c> fence: a fence line, the whitespace between a <c>json</c> fence line and its open tag, and the text
    /// from a wrapped block's close tag to the end of its closing fence. A run that reaches it is decided at once, so
    /// held text stays bounded however the answer is split.
    /// </summary>
    private const int MaxHeldLength = 256;

    /// <summary>
    /// The most characters of a chunk added to the open block before it is scanned.
    /// </summary>
    private const int SliceLength = 4096;

    /// <summary>
    /// The options.
    /// </summary>
    private readonly A2UIResponseParserOptions _options;

    /// <summary>
    /// Whether messages are inside tags; false when the whole input is the JSON of one block.
    /// </summary>
    private readonly bool _wrapped;

    /// <summary>
    /// Text outside blocks that has not been returned yet.
    /// </summary>
    private readonly StringBuilder _text = new();

    /// <summary>
    /// The unread part of the open block.
    /// </summary>
    private char[] _buffer = new char[256];

    /// <summary>
    /// How many characters of <see cref="_buffer"/> are in use.
    /// </summary>
    private int _length;

    /// <summary>
    /// Where the scan of the open block goes on, in <see cref="_buffer"/>.
    /// </summary>
    private int _position;

    /// <summary>
    /// Where the message being read starts, in <see cref="_buffer"/>.
    /// </summary>
    private int _itemStart;

    /// <summary>
    /// How many characters the open block has received.
    /// </summary>
    private int _blockLength;

    /// <summary>
    /// What the open block holds, once its first character has been seen.
    /// </summary>
    private BlockShape _shape;

    /// <summary>
    /// How deeply the scan is nested in the block's JSON.
    /// </summary>
    private int _depth;

    /// <summary>
    /// The bracket that opened each level of the block's JSON, from the outermost.
    /// </summary>
    private readonly char[] _openers = new char[JsonChecks.MaxDepth + 2];

    /// <summary>
    /// Whether the scan is inside a JSON string.
    /// </summary>
    private bool _inString;

    /// <summary>
    /// Whether the string the scan is inside opened with a curly quote.
    /// </summary>
    private bool _curlyString;

    /// <summary>
    /// Whether the block's array has just had a message, so a comma or its end must come next.
    /// </summary>
    private bool _needComma;

    /// <summary>
    /// The comment the scan is inside, if any.
    /// </summary>
    private CommentKind _comment;

    /// <summary>
    /// Whether the block's outermost JSON value has closed.
    /// </summary>
    private bool _closed;

    /// <summary>
    /// The closers the scan put back in the message being read, each a run of one closer at its offset from
    /// <see cref="_itemStart"/>, for <see cref="EmitMessage"/> to insert. The buffer itself keeps what the model wrote.
    /// </summary>
    private readonly List<(int Offset, char Closer, int Count)> _repairs = [];

    /// <summary>
    /// Whether the open block had closers put back, so stray closers after its JSON are skipped.
    /// </summary>
    private bool _repaired;

    /// <summary>
    /// Whether the open block was rejected, so the rest of it is skipped.
    /// </summary>
    private bool _rejected;

    /// <summary>
    /// Whether a block is open.
    /// </summary>
    private bool _inBlock;

    /// <summary>
    /// Whether the text being read starts a segment: the answer, or the text after a block. Its leading whitespace
    /// and backticks are dropped.
    /// </summary>
    private bool _atSegmentStart = true;

    /// <summary>
    /// Whether the segment being read follows a block, so a Markdown fence that closes the block's fence may start it.
    /// </summary>
    private bool _afterBlock;

    /// <summary>
    /// How many messages have been returned.
    /// </summary>
    private int _messages;

    /// <summary>
    /// Whether <see cref="Complete"/> has run.
    /// </summary>
    private bool _completed;

    /// <summary>
    /// Whether the answer is read losslessly, as <see cref="A2UIResponseParserOptions.Lossless"/> asks.
    /// </summary>
    private readonly bool _lossless;

    /// <summary>
    /// The open block's messages and errors, held until the block closes; lossless mode only.
    /// </summary>
    private readonly List<A2UIResponsePart> _blockParts = [];

    /// <summary>
    /// How many UTF-16 code units of text have been returned; lossless mode only.
    /// </summary>
    private int _textLength;

    /// <summary>
    /// How many blocks have been returned; lossless mode only.
    /// </summary>
    private int _blocks;

    /// <summary>
    /// Where the start of <see cref="_text"/> is in its line: after this many leading spaces, or -1 when the rest of the
    /// line is plain text. Lossless mode only.
    /// </summary>
    private int _column;

    /// <summary>
    /// The character of the open Markdown code fence, or <c>\0</c> outside one; lossless mode only.
    /// </summary>
    private char _fenceChar;

    /// <summary>
    /// How many characters opened the open Markdown code fence; lossless mode only.
    /// </summary>
    private int _fenceLength;

    /// <summary>
    /// The character of the <c>json</c> fence that wraps the open block, or the block that has just closed while its
    /// closing fence may still follow; <c>\0</c> when there is none.
    /// </summary>
    private char _wrapperChar;

    /// <summary>
    /// How many characters opened the <c>json</c> fence in <see cref="_wrapperChar"/>.
    /// </summary>
    private int _wrapperLength;

    /// <summary>
    /// The characters taken out of the text for the open block so far, fence lines included; lossless mode only.
    /// </summary>
    private readonly StringBuilder _source = new();

    /// <summary>
    /// A wrapped block that has closed, held until it is known whether a closing fence follows; lossless mode only.
    /// </summary>
    private A2UIBlockPart? _heldBlock;

    /// <summary>
    /// Whether the rejected open block is still read as JSON, its strings and comments followed, so that only its own
    /// close tag ends it. True when the block was rejected inside its JSON value.
    /// </summary>
    private bool _trackJson;

    /// <summary>
    /// How many characters of the answer have been read; lossless mode only.
    /// </summary>
    private int _answerLength;

    /// <summary>
    /// Whether the answer passed <see cref="A2UIResponseParserOptions.MaxAnswerLength"/>, so the rest of it is ignored.
    /// </summary>
    private bool _truncated;

    /// <summary>
    /// Whether the last character read in lossless mode was a carriage return that ended a line, so a line feed right
    /// after it belongs to the same line break.
    /// </summary>
    private bool _afterCr;

    /// <summary>
    /// The number of backticks that opened the Markdown code span the text is in, or 0 outside one; lossless mode only.
    /// </summary>
    private int _spanTicks;

    /// <summary>
    /// How many backticks the run being read holds so far; lossless mode only.
    /// </summary>
    private int _tickRun;

    /// <summary>
    /// Whether the last character of the text was a backslash that escapes the next one; lossless mode only.
    /// </summary>
    private bool _escaped;

    /// <summary>
    /// Whether the line being read has anything but spaces and tabs; lossless mode only.
    /// </summary>
    private bool _lineHasContent;

    /// <summary>
    /// The column where the content of the last Markdown list item starts, or 0 outside a list; lossless mode only.
    /// </summary>
    private int _listIndent;

    /// <summary>
    /// The column where the content of the list item that holds the open Markdown code fence starts, or 0 when the
    /// fence is not in a list item; lossless mode only.
    /// </summary>
    private int _fenceIndent;

    /// <summary>
    /// Whether the rest of the line being read belongs to a fence line, so it opens no code span; lossless mode only.
    /// </summary>
    private bool _inFenceLine;

    /// <summary>
    /// Creates a reader for one answer.
    /// </summary>
    /// <param name="options">The options, or null for the defaults.</param>
    public A2UIResponseStream(A2UIResponseParserOptions? options = null)
        : this(options, wrapped: true)
    {
    }

    /// <summary>
    /// Creates a reader for one answer, with or without tags around the JSON.
    /// </summary>
    /// <param name="options">The options, or null for the defaults.</param>
    /// <param name="wrapped">Whether messages are inside tags; false when the whole input is the JSON of one block.</param>
    internal A2UIResponseStream(A2UIResponseParserOptions? options, bool wrapped)
    {
        _options = options ?? new A2UIResponseParserOptions();
        _wrapped = wrapped;
        _inBlock = !wrapped;
        _lossless = _options.Lossless && wrapped;
    }

    /// <summary>
    /// What a block holds.
    /// </summary>
    private enum BlockShape
    {
        /// <summary>
        /// Nothing has been seen yet.
        /// </summary>
        Unknown,

        /// <summary>
        /// A JSON array of messages.
        /// </summary>
        Array,

        /// <summary>
        /// A single message.
        /// </summary>
        Object,
    }

    /// <summary>
    /// What follows a piece of text outside blocks.
    /// </summary>
    private enum TextEnd
    {
        /// <summary>
        /// More text of the same segment may follow.
        /// </summary>
        Open,

        /// <summary>
        /// A block follows.
        /// </summary>
        Block,

        /// <summary>
        /// The answer ends.
        /// </summary>
        Answer,
    }

    /// <summary>
    /// A comment in the block's JSON.
    /// </summary>
    private enum CommentKind
    {
        /// <summary>
        /// Not in a comment.
        /// </summary>
        None,

        /// <summary>
        /// A <c>//</c> comment, which ends at the line's end.
        /// </summary>
        Line,

        /// <summary>
        /// A <c>/*</c> comment, which ends at <c>*/</c>.
        /// </summary>
        Block,
    }

    /// <summary>
    /// The result of reading a character as part of a comment.
    /// </summary>
    private enum CommentStep
    {
        /// <summary>
        /// The character does not start or continue a comment.
        /// </summary>
        NotComment,

        /// <summary>
        /// The text ends before it can be told whether a comment starts or ends.
        /// </summary>
        Wait,

        /// <summary>
        /// The character, and maybe the one after it, belong to a comment and were skipped.
        /// </summary>
        Skipped,
    }

    /// <summary>
    /// The result of looking for a close tag at a position.
    /// </summary>
    private enum TagMatch
    {
        /// <summary>
        /// No close tag starts there.
        /// </summary>
        None,

        /// <summary>
        /// A close tag may start there, but the text ends before it can tell.
        /// </summary>
        Partial,

        /// <summary>
        /// A close tag starts there.
        /// </summary>
        Full,
    }

    /// <summary>
    /// What the start of a line means in lossless mode.
    /// </summary>
    private enum LineStep
    {
        /// <summary>
        /// The rest of the line is plain text.
        /// </summary>
        Plain,

        /// <summary>
        /// The text ends before it can be told.
        /// </summary>
        Wait,

        /// <summary>
        /// The line opens or closes a Markdown code fence, and is text.
        /// </summary>
        Fence,

        /// <summary>
        /// A block starts there.
        /// </summary>
        Block,
    }

    /// <summary>
    /// Reads the next chunk of the answer.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="chunk"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="Complete"/> has already run.</exception>
    /// <returns>
    /// The parts the chunk completes, in order; empty when it completes none. In lossless mode, the chunk that takes the
    /// answer past <see cref="A2UIResponseParserOptions.MaxAnswerLength"/> ends the answer at that length, as
    /// <see cref="Complete"/> would, and adds an <see cref="A2UIErrorPart"/>; every chunk after it returns nothing.
    /// </returns>
    /// <param name="chunk">The chunk.</param>
    public IReadOnlyList<A2UIResponsePart> Append(string chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        List<A2UIResponsePart> parts = [];
        if (_truncated)
        {
            return parts;
        }

        if (_completed)
        {
            throw new InvalidOperationException("The answer is complete; start a new stream for the next one.");
        }

        int room = _options.MaxAnswerLength - _answerLength;
        if (_lossless && chunk.Length > room)
        {
            // Read the answer up to the limit, end it there as Complete would, and ignore the rest.
            Read(chunk.AsMemory(0, Math.Max(0, room)), parts);
            _answerLength = _options.MaxAnswerLength;
            _truncated = true;
            _completed = true;
            CompleteLossless(parts);
            parts.Add(new A2UIErrorPart($"The answer is longer than {_options.MaxAnswerLength} characters; the rest of it was not read."));
            return parts;
        }

        _answerLength += chunk.Length;
        Read(chunk.AsMemory(), parts);
        return parts;
    }

    /// <summary>
    /// Ends the answer and returns what was held back: the last text, and an error for a block that never closed.
    /// Calling it again returns nothing.
    /// </summary>
    /// <returns>The remaining parts, in order.</returns>
    public IReadOnlyList<A2UIResponsePart> Complete()
    {
        List<A2UIResponsePart> parts = [];
        if (_completed)
        {
            return parts;
        }

        _completed = true;
        if (_lossless)
        {
            CompleteLossless(parts);
            return parts;
        }

        if (_inBlock && !_rejected)
        {
            if (_shape == BlockShape.Unknown)
            {
                parts.Add(new A2UIErrorPart(_wrapped ? "The answer ended inside an A2UI JSON block with nothing in it." : "The JSON is empty."));
            }
            else if (!_closed)
            {
                parts.Add(new A2UIErrorPart(_wrapped
                    ? $"The answer ended inside an A2UI JSON block before its JSON was complete. Close every block with {A2UIResponseParser.CloseTag}."
                    : "The JSON ended before it was complete."));
            }
            else if (_comment != CommentKind.None || (_position < _length && _buffer[_position] == '/'))
            {
                parts.Add(new A2UIErrorPart(_wrapped
                    ? "The answer ended inside an unfinished comment in an A2UI JSON block."
                    : "The JSON ends with an unfinished comment."));
            }
        }

        if (_text.Length > 0)
        {
            EmitText(_text.ToString(), parts, TextEnd.Answer);
            _text.Clear();
        }

        return parts;
    }

    /// <summary>
    /// Reads text of the answer, returning the parts it completes.
    /// </summary>
    /// <param name="pending">The text.</param>
    /// <param name="parts">Receives the parts.</param>
    private void Read(ReadOnlyMemory<char> pending, List<A2UIResponsePart> parts)
    {
        while (pending.Length > 0)
        {
            if (_inBlock)
            {
                // In lossless mode a block's messages and errors are held until it closes, then returned as one part.
                List<A2UIResponsePart> target = _lossless ? _blockParts : parts;

                // Feed the block a slice at a time, never past its limit, so a large chunk cannot grow the buffer past
                // the limit and text after the close tag is not counted as part of the block.
                int allowance = _rejected ? SliceLength : _options.MaxBlockLength - _blockLength;
                if (allowance <= 0)
                {
                    Reject(target, $"The A2UI JSON block is longer than {_options.MaxBlockLength} characters.");
                    continue;
                }

                int take = Math.Min(pending.Length, Math.Min(SliceLength, allowance));
                AppendToBlock(pending.Span[..take]);
                if (_lossless)
                {
                    _source.Append(pending.Span[..take]);
                }

                ReadOnlyMemory<char> rest = pending[take..];
                pending = ReadOnlyMemory<char>.Empty;
                int end = ScanBlock(target);
                if (end < 0)
                {
                    pending = rest;
                    continue;
                }

                pending = string.Concat(_buffer.AsSpan(end, _length - end), rest.Span).AsMemory();
                if (_lossless)
                {
                    // What follows the close tag is the tail of what was added to the block, and is not the block's.
                    _source.Length -= _length - end;
                    A2UIBlockPart block = TakeBlock(null);

                    // A wrapped block waits for its closing fence, which belongs to its source.
                    if (block.Wrapped)
                    {
                        _heldBlock = block;
                    }
                    else
                    {
                        EmitBlock(block, parts);
                    }
                }

                EndBlock();
                continue;
            }

            if (_lossless)
            {
                _text.Append(pending.Span);
                pending = ReadLosslessText(parts, final: false);
                continue;
            }

            _text.Append(pending.Span);
            pending = ReadOnlyMemory<char>.Empty;
            string text = _text.ToString();
            int open = text.IndexOf(OpenTagStart, StringComparison.OrdinalIgnoreCase);
            while (open >= 0)
            {
                int close = OpenTagEnd(text, open);
                if (close == -1)
                {
                    // It may still be an open tag; wait for the rest.
                    break;
                }

                if (close > 0)
                {
                    EmitText(text[..open], parts, TextEnd.Block);
                    _text.Clear();
                    _inBlock = true;
                    _atSegmentStart = true;
                    pending = text.AsMemory(close);
                    break;
                }

                open = text.IndexOf(OpenTagStart, open + 1, StringComparison.OrdinalIgnoreCase);
            }

            if (_inBlock)
            {
                continue;
            }

            int cut = MayStartClosingFence(text) ? 0 : SafeTextEnd(text);
            EmitText(text[..cut], parts, TextEnd.Open);
            _text.Remove(0, cut);
        }
    }

    /// <summary>
    /// Ends a lossless answer: returns the held text, and a block that never closed with the error
    /// <c>The block was not closed.</c>
    /// </summary>
    /// <param name="parts">Receives the parts.</param>
    private void CompleteLossless(List<A2UIResponsePart> parts)
    {
        while (true)
        {
            if (_inBlock)
            {
                EmitBlock(TakeBlock("The block was not closed."), parts);
                ClearWrapper();
                return;
            }

            if (_heldBlock is null && _text.Length == 0)
            {
                return;
            }

            ReadOnlyMemory<char> rest = ReadLosslessText(parts, final: true);
            if (_inBlock)
            {
                Read(rest, parts);
            }
        }
    }

    /// <summary>
    /// Reads the text held in <see cref="_text"/> in lossless mode, returning all of it that cannot start a block and
    /// holding back the rest: a line start that may still become an open tag or a Markdown fence line, and the
    /// whitespace after a wrapped block that may still lead to its closing fence.
    /// </summary>
    /// <returns>The text after an open tag when a block starts, otherwise nothing.</returns>
    /// <param name="parts">Receives the text and blocks.</param>
    /// <param name="final">Whether the answer has ended, so nothing may be held back.</param>
    private ReadOnlyMemory<char> ReadLosslessText(List<A2UIResponsePart> parts, bool final)
    {
        string text = _text.ToString();
        _text.Clear();
        if (_heldBlock is { } held)
        {
            // A wrapped block has closed. Its closing fence, and the whitespace before it, belong to the block and its
            // line break is text; without a closing fence, what follows is ordinary text.
            int fenceEnd = ClosingFenceEnd(text, final);
            if (fenceEnd == -1)
            {
                _text.Append(text);
                return ReadOnlyMemory<char>.Empty;
            }

            ClearWrapper();
            _heldBlock = null;
            if (fenceEnd >= 0)
            {
                held = held with { Source = string.Concat(held.Source, text.AsSpan(0, fenceEnd)) };
                text = text[fenceEnd..];
            }

            EmitBlock(held, parts);
        }

        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (_afterCr)
            {
                // A line feed right after a carriage return is the same line break.
                _afterCr = false;
                if (c == '\n')
                {
                    i++;
                    continue;
                }
            }

            if (_column < 0)
            {
                i = ScanPlainLine(text, i);
                if (i == text.Length)
                {
                    break;
                }

                EndLine(text[i]);
                i++;
                continue;
            }

            if (c is '\n' or '\r')
            {
                EndLine(c);
                i++;
                continue;
            }

            if (c == ' ')
            {
                i++;
                _column++;
                continue;
            }

            switch (ReadLineStart(text, i, final, out int start, out int next))
            {
                case LineStep.Wait:
                    EmitLosslessText(text.AsSpan(0, i), parts);
                    _text.Append(text, i, text.Length - i);
                    return ReadOnlyMemory<char>.Empty;
                case LineStep.Fence:
                    i = next;
                    _column = 0;
                    _lineHasContent = false;
                    _afterCr = text[next - 1] == '\r';
                    break;
                case LineStep.Block:
                    EmitLosslessText(text.AsSpan(0, start), parts);
                    _source.Append(text, start, next - start);
                    _inBlock = true;
                    return text.AsMemory(next);
                default:
                    _column = -1;
                    break;
            }
        }

        EmitLosslessText(text, parts);
        return ReadOnlyMemory<char>.Empty;
    }

    /// <summary>
    /// Reads the first character after a line's leading spaces in lossless mode, with <see cref="_column"/> spaces
    /// before it: a Markdown list marker, a fence line, an open tag, or plain text. Inside a code fence only a closing
    /// fence counts, and a line indented less than the list item that holds the fence ends the fence.
    /// </summary>
    /// <returns>What the line is.</returns>
    /// <param name="text">The text.</param>
    /// <param name="i">Where the character is.</param>
    /// <param name="final">Whether the answer has ended, so the line cannot grow.</param>
    /// <param name="start">Set to where a block's source starts, for <see cref="LineStep.Block"/>.</param>
    /// <param name="next">
    /// Set to where reading goes on: after the fence line for <see cref="LineStep.Fence"/>, after the open tag for
    /// <see cref="LineStep.Block"/>.
    /// </param>
    private LineStep ReadLineStart(string text, int i, bool final, out int start, out int next)
    {
        char c = text[i];
        int indent = _column;
        start = i;
        next = i;
        if (_fenceChar != '\0')
        {
            if (indent >= _fenceIndent)
            {
                return c is '`' or '~' && indent <= _fenceIndent + 3 ? ReadFence(text, i, final, _fenceIndent, out next) : LineStep.Plain;
            }

            // The line is outside the list item that holds the fence, so the item and its fence have ended.
            CloseFence();
        }

        if (indent <= _listIndent + 3 && (c is '-' or '+' or '*' || char.IsAsciiDigit(c)))
        {
            int content = ListMarkerEnd(text, i, final);
            if (content < 0)
            {
                return LineStep.Wait;
            }

            if (content > 0)
            {
                // A fence may open a list item; its content, and the fence's, starts after the marker.
                _listIndent = indent + content - i;
                if (text[content] is not ('`' or '~'))
                {
                    return LineStep.Plain;
                }

                LineStep step = ReadFence(text, content, final, _listIndent, out next);
                if (step == LineStep.Block)
                {
                    start = content;
                }

                return step;
            }
        }

        if (indent < _listIndent)
        {
            _listIndent = 0;
        }

        if (indent > _listIndent + 3)
        {
            return LineStep.Plain;
        }

        if (c is '`' or '~')
        {
            return ReadFence(text, i, final, _listIndent, out next);
        }

        if (c == '<' && indent <= 3 && _spanTicks == 0)
        {
            next = OpenTagAt(text, i, final);
            return next < 0 ? LineStep.Wait : next > 0 ? LineStep.Block : LineStep.Plain;
        }

        return LineStep.Plain;
    }

    /// <summary>
    /// Reads a fence line with <see cref="ReadFenceLine"/>, and records the list indentation of a code fence it opens.
    /// </summary>
    /// <returns>What the line is.</returns>
    /// <param name="text">The text.</param>
    /// <param name="start">Where the line's first backtick or tilde is.</param>
    /// <param name="final">Whether the answer has ended, so the line cannot grow.</param>
    /// <param name="indent">The column where the content of the list item that holds the line starts, or 0.</param>
    /// <param name="next">Set as <see cref="ReadFenceLine"/> sets it.</param>
    private LineStep ReadFence(string text, int start, bool final, int indent, out int next)
    {
        bool open = _fenceChar != '\0';
        LineStep step = ReadFenceLine(text, start, final, out next);
        if (open != (_fenceChar != '\0'))
        {
            _fenceIndent = open ? 0 : indent;
            ClearSpan();

            // A closing fence line read from its first characters goes on as plain text, which is still the fence's.
            _inFenceLine = step == LineStep.Plain;
        }

        return step;
    }

    /// <summary>
    /// Returns where the content of a Markdown list item starts: after a bullet (<c>-</c>, <c>+</c>, <c>*</c>) or one
    /// to nine digits and a <c>.</c> or <c>)</c>, and one to four spaces, at a character that does not end the line.
    /// </summary>
    /// <returns>
    /// That index; 0 when no list marker starts there; -1 when the text ends before that can be told and
    /// <paramref name="final"/> is false.
    /// </returns>
    /// <param name="text">The text.</param>
    /// <param name="i">Where the marker would start.</param>
    /// <param name="final">Whether the answer has ended.</param>
    private static int ListMarkerEnd(string text, int i, bool final)
    {
        int j = i + 1;
        if (char.IsAsciiDigit(text[i]))
        {
            while (j < text.Length && j - i < 9 && char.IsAsciiDigit(text[j]))
            {
                j++;
            }

            if (j == text.Length)
            {
                return final ? 0 : -1;
            }

            if (text[j] is not ('.' or ')'))
            {
                return 0;
            }

            j++;
        }

        int content = j;
        while (content < text.Length && text[content] == ' ' && content - j < 5)
        {
            content++;
        }

        if (content == text.Length)
        {
            return final ? 0 : -1;
        }

        // Five spaces or more after the marker start indented code, which never opens a fence.
        int spaces = content - j;
        return spaces is 0 or 5 || text[content] is '\n' or '\r' ? 0 : content;
    }

    /// <summary>
    /// Reads plain text in lossless mode up to the end of its line, following Markdown code spans outside code fences.
    /// </summary>
    /// <returns>Where the line break is, or the text's length when the line goes on.</returns>
    /// <param name="text">The text.</param>
    /// <param name="i">Where to start.</param>
    private int ScanPlainLine(string text, int i)
    {
        if (_fenceChar != '\0' || _inFenceLine)
        {
            int lineBreak = text.AsSpan(i).IndexOfAny('\r', '\n');
            return lineBreak < 0 ? text.Length : i + lineBreak;
        }

        for (; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '\n' or '\r')
            {
                return i;
            }

            if (c is not (' ' or '\t'))
            {
                _lineHasContent = true;
            }

            if (c == '`')
            {
                // An escaped backtick is a literal one; any other joins the run being read.
                if (_escaped)
                {
                    _escaped = false;
                }
                else
                {
                    _tickRun++;
                }

                continue;
            }

            EndTickRun();

            // A backslash escapes the next character outside a code span; inside one it is literal.
            _escaped = !_escaped && c == '\\' && _spanTicks == 0;
        }

        return i;
    }

    /// <summary>
    /// Ends a run of backticks: it opens a code span outside one, and closes the open one when it is as long.
    /// </summary>
    private void EndTickRun()
    {
        if (_tickRun == 0)
        {
            return;
        }

        if (_spanTicks == 0)
        {
            _spanTicks = _tickRun;
        }
        else if (_spanTicks == _tickRun)
        {
            _spanTicks = 0;
        }

        _tickRun = 0;
    }

    /// <summary>
    /// Ends a line in lossless mode. A blank line ends the paragraph, and with it a code span that never closed.
    /// </summary>
    /// <param name="lineBreak">The line break's character: a line feed or a carriage return.</param>
    private void EndLine(char lineBreak)
    {
        EndTickRun();
        if (_column >= 0 || !_lineHasContent)
        {
            ClearSpan();
        }

        _escaped = false;
        _lineHasContent = false;
        _inFenceLine = false;
        _column = 0;
        _afterCr = lineBreak == '\r';
    }

    /// <summary>
    /// Forgets the open code span and the backticks and backslash being read.
    /// </summary>
    private void ClearSpan()
    {
        _spanTicks = 0;
        _tickRun = 0;
        _escaped = false;
    }

    /// <summary>
    /// Ends the open Markdown code fence.
    /// </summary>
    private void CloseFence()
    {
        _fenceChar = '\0';
        _fenceLength = 0;
        _fenceIndent = 0;
        ClearSpan();
    }

    /// <summary>
    /// Reads a line that starts, after its indentation, with a backtick or a tilde: a Markdown fence line that
    /// opens or closes a code fence, or a <c>json</c> fence line that wraps a block. Opens or closes the code fence, or
    /// records the wrapper, as the line says.
    /// </summary>
    /// <returns>What the line is.</returns>
    /// <param name="text">The text.</param>
    /// <param name="start">Where the line's first backtick or tilde is.</param>
    /// <param name="final">Whether the answer has ended, so the line cannot grow.</param>
    /// <param name="next">
    /// Set to where reading goes on: after the fence line for <see cref="LineStep.Fence"/>, after the open tag for
    /// <see cref="LineStep.Block"/>.
    /// </param>
    private LineStep ReadFenceLine(string text, int start, bool final, out int next)
    {
        char c = text[start];

        // Only the line's first MaxHeldLength characters decide what it is, so it is never held back for longer. A
        // longer line is a fence line when those characters say so, and never wraps a block.
        int visibleEnd = Math.Min(text.Length, start + MaxHeldLength);
        int newline = text.AsSpan(start, visibleEnd - start).IndexOfAny('\r', '\n');
        newline = newline < 0 ? -1 : start + newline;
        bool longLine = newline < 0 && visibleEnd - start == MaxHeldLength;
        bool known = newline >= 0 || longLine || final;
        int lineEnd = newline >= 0 ? newline : visibleEnd;
        int run = start;
        while (run < lineEnd && text[run] == c)
        {
            run++;
        }

        next = run;
        int count = run - start;
        if (run == lineEnd && !known)
        {
            return LineStep.Wait;
        }

        if (count < 3)
        {
            return LineStep.Plain;
        }

        ReadOnlySpan<char> info = text.AsSpan(run, lineEnd - run);
        if (_fenceChar != '\0')
        {
            if (c != _fenceChar || count < _fenceLength || !info.IsWhiteSpace())
            {
                return LineStep.Plain;
            }

            if (!known)
            {
                return LineStep.Wait;
            }

            _fenceChar = '\0';

            // Without its line break in sight, the rest of the line is the closing fence's, read as plain text.
            if (newline < 0)
            {
                return LineStep.Plain;
            }

            next = newline + 1;
            return LineStep.Fence;
        }

        // A backtick fence's info string has no backtick; with one, the line is inline code.
        if (c == '`' && info.Contains('`'))
        {
            return LineStep.Plain;
        }

        if (!known)
        {
            return LineStep.Wait;
        }

        if (newline < 0)
        {
            // A long line opens a code fence, and the rest of it is its info string; at the answer's end it opens none.
            if (longLine)
            {
                _fenceChar = c;
                _fenceLength = count;
            }

            return LineStep.Plain;
        }

        if (info.Trim().Equals("json", StringComparison.OrdinalIgnoreCase))
        {
            // At most MaxHeldLength whitespace characters may join the fence line to the open tag.
            int tag = newline + 1;
            int limit = Math.Min(text.Length, tag + MaxHeldLength);
            while (tag < limit && char.IsWhiteSpace(text[tag]))
            {
                tag++;
            }

            if (tag - newline - 1 < MaxHeldLength)
            {
                if (tag == text.Length && !final)
                {
                    return LineStep.Wait;
                }

                int close = tag < text.Length ? OpenTagAt(text, tag, final) : 0;
                if (close < 0)
                {
                    return LineStep.Wait;
                }

                if (close > 0)
                {
                    _wrapperChar = c;
                    _wrapperLength = count;
                    next = close;
                    return LineStep.Block;
                }
            }
        }

        _fenceChar = c;
        _fenceLength = count;
        next = newline + 1;
        return LineStep.Fence;
    }

    /// <summary>
    /// Returns where an open tag that starts at a position ends.
    /// </summary>
    /// <returns>
    /// The index after its <c>&gt;</c>; 0 when no open tag starts there; -1 when the text ends before that can be told
    /// and <paramref name="final"/> is false.
    /// </returns>
    /// <param name="text">The text.</param>
    /// <param name="start">The position.</param>
    /// <param name="final">Whether the answer has ended, so a partial tag is not a tag.</param>
    private static int OpenTagAt(string text, int start, bool final)
    {
        int compare = Math.Min(text.Length - start, OpenTagStart.Length);
        if (!OpenTagStart.AsSpan(0, compare).Equals(text.AsSpan(start, compare), StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        int end = compare < OpenTagStart.Length ? -1 : OpenTagEnd(text, start);
        return end < 0 && final ? 0 : end;
    }

    /// <summary>
    /// Returns where the fence that closes a closed block's <c>json</c> fence ends, after the whitespace that follows
    /// the close tag: past its fence characters and the spaces and tabs after them, before its line break. A closing
    /// fence whose line ends <see cref="MaxHeldLength"/> or more characters after the close tag does not count.
    /// </summary>
    /// <returns>
    /// That index; -1 when the text ends before it can be told and <paramref name="final"/> is false; -2 when no
    /// closing fence follows.
    /// </returns>
    /// <param name="text">The text after the close tag.</param>
    /// <param name="final">Whether the answer has ended.</param>
    private int ClosingFenceEnd(string text, bool final)
    {
        // A closing fence counts only when its line ends within MaxHeldLength characters of the close tag, so the text
        // after a wrapped block is never held back for longer. Undecided at that length means no closing fence.
        int end = ClosingFenceEndUnbounded(text, final);
        if (end >= MaxHeldLength || (end == -1 && text.Length >= MaxHeldLength))
        {
            return -2;
        }

        return end;
    }

    /// <summary>
    /// Returns where the fence that closes a closed block's <c>json</c> fence ends, however far from the close tag.
    /// </summary>
    /// <returns>As <see cref="ClosingFenceEnd"/> does.</returns>
    /// <param name="text">The text after the close tag.</param>
    /// <param name="final">Whether the answer has ended.</param>
    private int ClosingFenceEndUnbounded(string text, bool final)
    {
        int start = 0;
        while (start < text.Length && char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        int run = start;
        while (run < text.Length && text[run] == _wrapperChar)
        {
            run++;
        }

        if (run == text.Length && !final)
        {
            return -1;
        }

        if (run - start < _wrapperLength)
        {
            return -2;
        }

        int end = run;
        while (end < text.Length && text[end] is ' ' or '\t')
        {
            end++;
        }

        if (end == text.Length)
        {
            return final ? end : -1;
        }

        return text[end] is '\n' or '\r' ? end : -2;
    }

    /// <summary>
    /// Makes the open block's part from the messages and errors held for it, and forgets them, with the characters
    /// taken out of the text for it so far.
    /// </summary>
    /// <returns>The part, with the next index and the text returned so far as its offset.</returns>
    /// <param name="error">The block's error, or null to use its first held error, if any.</param>
    private A2UIBlockPart TakeBlock(string? error)
    {
        List<JsonObject> messages = [];
        foreach (A2UIResponsePart part in _blockParts)
        {
            if (part is A2UIMessagePart message)
            {
                messages.Add(message.Message);
            }
            else if (part is A2UIErrorPart failure)
            {
                error ??= failure.Error;
            }
        }

        _blockParts.Clear();
        string source = _source.ToString();
        _source.Clear();
        return new A2UIBlockPart(_blocks, _textLength, messages, error, _wrapperChar != '\0', source);
    }

    /// <summary>
    /// Returns a block in lossless mode.
    /// </summary>
    /// <param name="block">The block, made by <see cref="TakeBlock"/> with no text or block returned since.</param>
    /// <param name="parts">Receives the block.</param>
    private void EmitBlock(A2UIBlockPart block, List<A2UIResponsePart> parts)
    {
        parts.Add(block);
        _blocks++;
    }

    /// <summary>
    /// Returns text in lossless mode, exactly as written.
    /// </summary>
    /// <param name="text">The text; nothing is returned when it is empty.</param>
    /// <param name="parts">Receives the text.</param>
    private void EmitLosslessText(ReadOnlySpan<char> text, List<A2UIResponsePart> parts)
    {
        if (text.IsEmpty)
        {
            return;
        }

        parts.Add(new A2UITextPart(text.ToString()));
        _textLength += text.Length;
    }

    /// <summary>
    /// Forgets the <c>json</c> fence of the open block, or of the block that has just closed.
    /// </summary>
    private void ClearWrapper()
    {
        _wrapperChar = '\0';
        _wrapperLength = 0;
    }

    /// <summary>
    /// Returns where an open tag that starts at a position ends.
    /// </summary>
    /// <returns>The index after its <c>&gt;</c>; -1 when the text ends before that can be told; 0 when no open tag starts there.</returns>
    /// <param name="text">The text.</param>
    /// <param name="start">Where <see cref="OpenTagStart"/> was found.</param>
    private static int OpenTagEnd(string text, int start)
    {
        int i = start + OpenTagStart.Length;
        if (i >= text.Length)
        {
            return -1;
        }

        if (text[i] == '>')
        {
            return i + 1;
        }

        if (!char.IsWhiteSpace(text[i]))
        {
            return 0;
        }

        // The whole tag, from its < to its >, may be at most MaxOpenTagLength characters, however the text is split.
        int limit = Math.Min(text.Length, start + MaxOpenTagLength);
        int end = text.IndexOf('>', i, limit - i);
        if (end >= 0)
        {
            return end + 1;
        }

        return limit - start >= MaxOpenTagLength ? 0 : -1;
    }

    /// <summary>
    /// Returns how much of the text outside blocks can be returned now: all of it but a tail that could start an open
    /// tag, or a Markdown fence, whole or partly written, and whitespace that would be dropped if a tag follows.
    /// </summary>
    /// <param name="text">The text.</param>
    private static int SafeTextEnd(string text)
    {
        int cut = text.Length;
        for (int i = Math.Max(0, text.Length - MaxOpenTagLength); i < text.Length; i++)
        {
            if (text[i] != '<')
            {
                continue;
            }

            int rest = text.Length - i;
            bool prefix = rest < OpenTagStart.Length
                && OpenTagStart.AsSpan(0, rest).Equals(text.AsSpan(i), StringComparison.OrdinalIgnoreCase);
            if (prefix || (rest >= OpenTagStart.Length && OpenTagEnd(text, i) == -1
                && text.AsSpan(i, OpenTagStart.Length).Equals(OpenTagStart, StringComparison.OrdinalIgnoreCase)))
            {
                cut = i;
                break;
            }
        }

        int fence = TrailingFenceStart(text, cut);

        // A line of one or two backticks may still become a fence.
        int ticks = cut;
        while (ticks > 0 && text[ticks - 1] == '`')
        {
            ticks--;
        }

        if (cut - ticks is 1 or 2)
        {
            int lineStart = ticks;
            while (lineStart > 0 && text[lineStart - 1] is ' ' or '\t')
            {
                lineStart--;
            }

            if (lineStart == 0 || text[lineStart - 1] is '\n' or '\r')
            {
                return Math.Min(fence, TrailingWhitespaceStart(text, ticks));
            }
        }

        return fence;
    }

    /// <summary>
    /// Returns where a run of whitespace, or a Markdown fence line such as <c>```json</c> with the whitespace around
    /// it, that ends at a position begins. A fence counts only when its backticks start a line.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="end">Where the run ends.</param>
    private static int TrailingFenceStart(string text, int end)
    {
        int i = TrailingWhitespaceStart(text, end);
        int word = i;
        while (word > 0 && (char.IsAsciiLetterOrDigit(text[word - 1]) || text[word - 1] is '-' or '+' or '_'))
        {
            word--;
        }

        int ticks = word;
        while (ticks > 0 && text[ticks - 1] == '`')
        {
            ticks--;
        }

        if (word - ticks != 3)
        {
            return i;
        }

        int lineStart = ticks;
        while (lineStart > 0 && text[lineStart - 1] is ' ' or '\t')
        {
            lineStart--;
        }

        return lineStart == 0 || text[lineStart - 1] is '\n' or '\r' ? TrailingWhitespaceStart(text, ticks) : i;
    }

    /// <summary>
    /// Returns where a run of whitespace that ends at a position begins.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="end">Where the run ends.</param>
    private static int TrailingWhitespaceStart(string text, int end)
    {
        int i = end;
        while (i > 0 && char.IsWhiteSpace(text[i - 1]))
        {
            i--;
        }

        return i;
    }

    /// <summary>
    /// Returns whether the text right after a block may still turn into the Markdown fence that closes the block's
    /// fence, so it must wait for more text: whitespace and then one or two backticks.
    /// </summary>
    /// <param name="text">The text outside blocks that has not been returned yet.</param>
    private bool MayStartClosingFence(string text)
    {
        if (!_atSegmentStart || !_afterBlock)
        {
            return false;
        }

        string rest = text.TrimStart();
        return rest.Length is > 0 and < 3 && rest.All(c => c == '`');
    }

    /// <summary>
    /// Returns text outside blocks as a part. At the start of a segment, leading whitespace is dropped, and right after
    /// a block so is the Markdown fence line that closes the block's fence. Before a block, the fence line that opens
    /// the block's fence and the whitespace are dropped; at the end of the answer, only the whitespace is. Backticks
    /// anywhere else are the answer's own Markdown and are kept.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="parts">Receives the part.</param>
    /// <param name="textEnd">What follows the text.</param>
    private void EmitText(string text, List<A2UIResponsePart> parts, TextEnd textEnd)
    {
        int start = 0;
        if (_atSegmentStart)
        {
            start = text.Length - text.AsSpan().TrimStart().Length;
            if (_afterBlock && text.AsSpan(start).StartsWith("```", StringComparison.Ordinal)
                && (start + 3 == text.Length || char.IsWhiteSpace(text[start + 3])))
            {
                start += 3;
                start = text.Length - text.AsSpan(start).TrimStart().Length;
            }
        }

        int end = textEnd switch
        {
            TextEnd.Block => TrailingFenceStart(text, text.Length),
            TextEnd.Answer => TrailingWhitespaceStart(text, text.Length),
            _ => text.Length,
        };
        if (end > start)
        {
            _atSegmentStart = false;
            parts.Add(new A2UITextPart(text[start..end]));
        }
    }

    /// <summary>
    /// Adds text to the open block.
    /// </summary>
    /// <param name="text">The text.</param>
    private void AppendToBlock(ReadOnlySpan<char> text)
    {
        _blockLength += text.Length;
        if (_length + text.Length > _buffer.Length)
        {
            Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _length + text.Length));
        }

        text.CopyTo(_buffer.AsSpan(_length));
        _length += text.Length;
    }

    /// <summary>
    /// Reads the open block as far as it has arrived, returning each message whose JSON closes.
    /// </summary>
    /// <returns>Where the text after the block's close tag starts in <see cref="_buffer"/>, or -1 while the block is open.</returns>
    /// <param name="parts">Receives messages and errors.</param>
    private int ScanBlock(List<A2UIResponsePart> parts)
    {
        while (_position < _length)
        {
            char c = _buffer[_position];
            if (_inString)
            {
                if (c == '\\')
                {
                    if (_position + 1 >= _length)
                    {
                        break;
                    }

                    _position += 2;
                    continue;
                }

                _inString = _curlyString ? c is not ('"' or '\u201C' or '\u201D') : c != '"';
                _position++;
                continue;
            }

            // A close tag ends the block outside strings and /* */ comments. A // comment ends at a close tag, since
            // a model may put one on the same line as its last comment.
            if (c == '<' && _wrapped && _comment != CommentKind.Block)
            {
                TagMatch match = CloseTagAt(_position, out int end);
                if (match == TagMatch.Partial)
                {
                    break;
                }

                if (match == TagMatch.Full)
                {
                    FinishBlock(parts);
                    return end;
                }
            }

            if (_rejected && !_trackJson)
            {
                _position++;
                continue;
            }

            if (_comment != CommentKind.None || c == '/')
            {
                CommentStep step = StepComment(c);
                if (step == CommentStep.Wait)
                {
                    break;
                }

                if (step == CommentStep.Skipped)
                {
                    continue;
                }
            }

            if (_rejected)
            {
                // Skip the rest of the JSON, following its strings to the block's own close tag.
                if (c is '"' or '\u201C' or '\u201D')
                {
                    _inString = true;
                    _curlyString = c != '"';
                }

                _position++;
                continue;
            }

            if (_shape == BlockShape.Unknown)
            {
                if (!StartPayload(c, parts))
                {
                    break;
                }

                continue;
            }

            if (_closed)
            {
                // A model that lost closers at the end of a block often writes a few more after it.
                if (_repaired && c is '}' or ']')
                {
                    _position++;
                    continue;
                }

                if (!char.IsWhiteSpace(c) && c != '`')
                {
                    Reject(parts, "The A2UI JSON block has text after its JSON. Put only a JSON array of messages in a block.");
                    continue;
                }

                _position++;
                continue;
            }

            ScanJson(c, parts);
        }

        Compact();
        return -1;
    }

    /// <summary>
    /// Skips a character that starts, continues or ends a <c>//</c> or <c>/*</c> comment outside strings, as the JSON
    /// reader allows comments.
    /// </summary>
    /// <returns>Whether the character was skipped, or the scan must wait for more text.</returns>
    /// <param name="c">The character at the scan position.</param>
    private CommentStep StepComment(char c)
    {
        bool hasNext = _position + 1 < _length;
        char next = hasNext ? _buffer[_position + 1] : '\0';
        switch (_comment)
        {
            case CommentKind.Line:
                _comment = c == '\n' ? CommentKind.None : CommentKind.Line;
                _position++;
                return CommentStep.Skipped;
            case CommentKind.Block when c == '*':
                if (!hasNext)
                {
                    return CommentStep.Wait;
                }

                _comment = next == '/' ? CommentKind.None : CommentKind.Block;
                _position += next == '/' ? 2 : 1;
                return CommentStep.Skipped;
            case CommentKind.Block:
                _position++;
                return CommentStep.Skipped;
            default:
                if (!hasNext)
                {
                    return CommentStep.Wait;
                }

                if (next is not ('/' or '*'))
                {
                    return CommentStep.NotComment;
                }

                _comment = next == '/' ? CommentKind.Line : CommentKind.Block;
                _position += 2;
                return CommentStep.Skipped;
        }
    }

    /// <summary>
    /// Reads the first characters of a block: whitespace, a Markdown fence line, then the <c>[</c> or <c>{</c> that
    /// starts its JSON.
    /// </summary>
    /// <returns>False when the scan must wait for more text.</returns>
    /// <param name="c">The character at the scan position.</param>
    /// <param name="parts">Receives an error when the block does not start with JSON.</param>
    private bool StartPayload(char c, List<A2UIResponsePart> parts)
    {
        if (char.IsWhiteSpace(c))
        {
            _position++;
            return true;
        }

        if (c == '`')
        {
            return SkipInnerFence(parts);
        }

        if (c == '[')
        {
            _shape = BlockShape.Array;
            _openers[0] = c;
            _depth = 1;
            _position++;
            return true;
        }

        if (c == '{')
        {
            _shape = BlockShape.Object;
            _itemStart = _position;
            _openers[0] = c;
            _depth = 1;
            _position++;
            return true;
        }

        Reject(parts, "An A2UI JSON block must hold a JSON array of messages.");
        return true;
    }

    /// <summary>
    /// Skips a Markdown fence line inside a block, before its JSON: three or more backticks and an info string without
    /// backticks, up to the line break. Anything else that starts with a backtick rejects the block, and a close tag on
    /// the fence line ends it.
    /// </summary>
    /// <returns>False when the scan must wait for more text.</returns>
    /// <param name="parts">Receives an error when the block does not start with a fence line.</param>
    private bool SkipInnerFence(List<A2UIResponsePart> parts)
    {
        int run = _position;
        while (run < _length && _buffer[run] == '`')
        {
            run++;
        }

        if (run == _length)
        {
            return false;
        }

        if (run - _position >= 3)
        {
            int i = run;
            for (; i < _length; i++)
            {
                char c = _buffer[i];
                if (c is '\n' or '\r')
                {
                    _position = i + 1;
                    return true;
                }

                if (c == '<')
                {
                    TagMatch match = CloseTagAt(i, out _);
                    if (match == TagMatch.Partial)
                    {
                        return false;
                    }

                    if (match == TagMatch.Full)
                    {
                        // The scan reads the close tag next, which ends the empty block.
                        _position = i;
                        return true;
                    }
                }

                if (c == '`')
                {
                    break;
                }
            }

            // Without its line break in sight, the fence line may still be arriving.
            if (i == _length)
            {
                return false;
            }
        }

        Reject(parts, "An A2UI JSON block must hold a JSON array of messages.");
        return true;
    }

    /// <summary>
    /// Reads one character of the block's JSON outside strings, returning a message when its object closes.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <param name="parts">Receives messages and errors.</param>
    private void ScanJson(char c, List<A2UIResponsePart> parts)
    {
        bool betweenItems = _shape == BlockShape.Array && _depth == 1;
        switch (c)
        {
            case '"' or '\u201C' or '\u201D':
                if (betweenItems)
                {
                    Reject(parts, "Each item of an A2UI JSON block must be a message object.");
                    return;
                }

                // A string opened with a curly quote may close with any double quote, as LenientJson straightens them.
                _inString = true;
                _curlyString = c != '"';
                break;
            case '{' or '[':
                if (betweenItems)
                {
                    if (c != '{')
                    {
                        Reject(parts, "Each item of an A2UI JSON block must be a message object.");
                        return;
                    }

                    if (_needComma)
                    {
                        Reject(parts, "The messages in an A2UI JSON block must be separated by commas.");
                        return;
                    }

                    _itemStart = _position;
                }

                _depth++;
                if (_depth > JsonChecks.MaxDepth + 2)
                {
                    Reject(parts, $"The JSON in the A2UI JSON block is nested more than {JsonChecks.MaxDepth} levels deep.");
                    return;
                }

                _openers[_depth - 1] = c;
                break;
            case '}' or ']':
                char opener = c == '}' ? '{' : '[';
                if (_openers[_depth - 1] != opener && !CloseLostBrackets(opener, parts))
                {
                    Reject(parts, $"The JSON in the A2UI JSON block has a '{c}' that does not match the bracket it closes.");
                    return;
                }

                if (_rejected)
                {
                    return;
                }

                _depth--;
                if (_depth == 1 && _shape == BlockShape.Array && c == '}')
                {
                    if (!EmitMessage(_itemStart, _position + 1, parts))
                    {
                        return;
                    }

                    _needComma = true;
                }
                else if (_depth == 0)
                {
                    if (_shape == BlockShape.Object && !EmitMessage(_itemStart, _position + 1, parts))
                    {
                        return;
                    }

                    _closed = true;
                }

                break;
            case ',' when betweenItems:
                // One comma after each message; a trailing comma before ] is forgiven.
                if (!_needComma)
                {
                    Reject(parts, "An A2UI JSON block has a comma where a message should be.");
                    return;
                }

                _needComma = false;
                break;
            default:
                if (betweenItems && !char.IsWhiteSpace(c))
                {
                    Reject(parts, "Each item of an A2UI JSON block must be a message object.");
                    return;
                }

                break;
        }

        _position++;
    }

    /// <summary>
    /// Puts back the closers a model lost before a closer that does not match the innermost open bracket, when an
    /// open bracket further out is the closer's own: the brackets in between close, as a reader of HTML closes the
    /// elements a writer forgot. Models drop them at the deep end of a block, writing <c>}]</c> after the last
    /// component where <c>}]}}]</c> belongs. Where the block's array is the bracket closed, the message closes too.
    /// The repaired message is parsed and checked as any other, so a repair never lets an invalid message through.
    /// </summary>
    /// <returns>False when no open bracket matches the closer, which leaves the block to be rejected.</returns>
    /// <param name="opener">The bracket the closer at the scan position closes.</param>
    /// <param name="parts">Receives the message the repair closes, or an error.</param>
    private bool CloseLostBrackets(char opener, List<A2UIResponsePart> parts)
    {
        int level = _depth - 2;
        while (level >= 0 && _openers[level] != opener)
        {
            level--;
        }

        if (level < 0)
        {
            return false;
        }

        // The search stops at the nearest opener of the closer's kind, so every bracket in between is the other kind.
        _repairs.Add((_position - _itemStart, opener == '{' ? ']' : '}', _depth - level - 1));
        _repaired = true;
        if (_shape == BlockShape.Array && level == 0)
        {
            _depth = 1;
            if (EmitMessage(_itemStart, _position, parts))
            {
                _needComma = true;
            }

            return true;
        }

        _depth = level + 1;
        return true;
    }

    /// <summary>
    /// The message's JSON as the model wrote it, with the closers <see cref="CloseLostBrackets"/> put back.
    /// </summary>
    /// <returns>The JSON to parse.</returns>
    /// <param name="start">Where the message's JSON starts in <see cref="_buffer"/>.</param>
    /// <param name="end">Where it ends.</param>
    private string Repaired(int start, int end)
    {
        if (_repairs.Count == 0)
        {
            return new string(_buffer, start, end - start);
        }

        StringBuilder json = new(end - start + 8);
        int at = start;
        foreach ((int offset, char closer, int count) in _repairs)
        {
            json.Append(_buffer, at, start + offset - at).Append(closer, count);
            at = start + offset;
        }

        return json.Append(_buffer, at, end - at).ToString();
    }

    /// <summary>
    /// Reads one message from the block and returns it, or rejects the block.
    /// </summary>
    /// <returns>False when the block was rejected.</returns>
    /// <param name="start">Where the message's JSON starts in <see cref="_buffer"/>.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="parts">Receives the message or an error.</param>
    private bool EmitMessage(int start, int end, List<A2UIResponsePart> parts)
    {
        int number = _messages + 1;
        if (_messages >= _options.MaxMessages)
        {
            Reject(parts, $"The answer holds more than {_options.MaxMessages} A2UI messages.");
            return false;
        }

        string json = Repaired(start, end);
        _repairs.Clear();
        if (!LenientJson.TryParse(json, out JsonNode? node, out string? error))
        {
            Reject(parts, $"A2UI message {number} is not valid JSON: {error}");
            return false;
        }

        if (CheckEnvelope(node, _options.AllowedMessages) is not { } message)
        {
            Reject(parts, $"A2UI message {number} {EnvelopeProblem(node, _options.AllowedMessages)}");
            return false;
        }

        _messages++;
        parts.Add(new A2UIMessagePart(message));
        return true;
    }

    /// <summary>
    /// Returns a message with a valid envelope, adding a missing <c>version</c>, or null when the envelope is wrong.
    /// </summary>
    /// <param name="node">The message.</param>
    /// <param name="allowed">The messages allowed.</param>
    private static JsonObject? CheckEnvelope(JsonNode? node, A2UIAgentMessages allowed) =>
        EnvelopeProblem(node, allowed) is null ? WithVersion((JsonObject)node!) : null;

    /// <summary>
    /// Returns what is wrong with a message's envelope, or null when nothing is.
    /// </summary>
    /// <param name="node">The message.</param>
    /// <param name="allowed">The messages allowed.</param>
    private static string? EnvelopeProblem(JsonNode? node, A2UIAgentMessages allowed)
    {
        if (node is not JsonObject message)
        {
            return "is not a JSON object.";
        }

        if (message.ContainsKey("version") && A2UIValues.AsString(message["version"]) != A2UIProtocol.Version)
        {
            return $"must have \"version\": \"{A2UIProtocol.Version}\".";
        }

        string? key = null;
        foreach ((string name, JsonNode? _) in message)
        {
            if (name == "version")
            {
                continue;
            }

            if (key is not null)
            {
                return "must hold exactly one message, such as 'createSurface' or 'updateComponents'.";
            }

            key = name;
        }

        if (key is null)
        {
            return "must hold a message, such as 'createSurface' or 'updateComponents'.";
        }

        A2UIAgentMessages kind = AgentMessageNames.FromKey(key);
        if (kind == A2UIAgentMessages.None)
        {
            return $"has the unknown message '{key}'.";
        }

        return (kind & allowed) == 0 ? $"is a '{key}' message, which is not allowed here." : null;
    }

    /// <summary>
    /// Returns the message with <c>version</c> first, adding it when it is missing.
    /// </summary>
    /// <param name="message">The message.</param>
    private static JsonObject WithVersion(JsonObject message)
    {
        if (message.ContainsKey("version"))
        {
            return message;
        }

        JsonObject result = new() { ["version"] = A2UIProtocol.Version };
        foreach ((string key, JsonNode? value) in message.ToList())
        {
            message.Remove(key);
            result[key] = value;
        }

        return result;
    }

    /// <summary>
    /// Looks for a close tag at a position of the block.
    /// </summary>
    /// <returns>Whether a close tag starts there.</returns>
    /// <param name="start">The position of a <c>&lt;</c>.</param>
    /// <param name="end">Set to the index after the tag when it is complete.</param>
    private TagMatch CloseTagAt(int start, out int end)
    {
        end = 0;
        int available = _length - start;
        int compare = Math.Min(available, CloseTagStart.Length);
        if (!CloseTagStart.AsSpan(0, compare).Equals(_buffer.AsSpan(start, compare), StringComparison.OrdinalIgnoreCase))
        {
            return TagMatch.None;
        }

        int i = start + CloseTagStart.Length;
        while (i < _length && char.IsWhiteSpace(_buffer[i]) && i - start < MaxOpenTagLength)
        {
            i++;
        }

        if (i >= _length)
        {
            return TagMatch.Partial;
        }

        if (_buffer[i] != '>')
        {
            return TagMatch.None;
        }

        end = i + 1;
        return TagMatch.Full;
    }

    /// <summary>
    /// Reports a block whose close tag arrived before its JSON was complete.
    /// </summary>
    /// <param name="parts">Receives the error.</param>
    private void FinishBlock(List<A2UIResponsePart> parts)
    {
        if (_rejected)
        {
            return;
        }

        if (_shape == BlockShape.Unknown)
        {
            parts.Add(new A2UIErrorPart("An A2UI JSON block is empty. Put a JSON array of messages in it."));
        }
        else if (!_closed)
        {
            parts.Add(new A2UIErrorPart("An A2UI JSON block closed before its JSON was complete."));
        }
    }

    /// <summary>
    /// Rejects the open block: reports the error and skips the rest of the block, up to its own close tag.
    /// </summary>
    /// <param name="parts">Receives the error.</param>
    /// <param name="error">What went wrong.</param>
    private void Reject(List<A2UIResponsePart> parts, string error)
    {
        parts.Add(new A2UIErrorPart(error));
        _rejected = true;

        // Inside the block's JSON value its strings and comments are still followed, so a close tag in a string does
        // not end the block and leave the rest of its JSON as text. Elsewhere the block's text is not JSON.
        _trackJson = _shape != BlockShape.Unknown && !_closed;
        if (!_trackJson)
        {
            _inString = false;
            _comment = CommentKind.None;
        }
    }

    /// <summary>
    /// Forgets the closed block and gets ready for text.
    /// </summary>
    private void EndBlock()
    {
        _inBlock = !_wrapped;
        _length = 0;
        _position = 0;
        _itemStart = 0;
        _blockLength = 0;
        _shape = BlockShape.Unknown;
        _depth = 0;
        _inString = false;
        _curlyString = false;
        _needComma = false;
        _comment = CommentKind.None;
        _closed = false;
        _repairs.Clear();
        _repaired = false;
        _rejected = false;
        _atSegmentStart = true;
        _afterBlock = true;

        // In lossless mode the rest of the close tag's line is plain text.
        _column = -1;
        _lineHasContent = true;
        _trackJson = false;
    }

    /// <summary>
    /// Drops the part of the block that has been read and is no longer needed, so a long block does not keep its
    /// returned messages in memory.
    /// </summary>
    private void Compact()
    {
        bool inMessage = !_rejected && _shape != BlockShape.Unknown && !_closed && (_shape == BlockShape.Object || _depth >= 2);
        int keep = inMessage ? _itemStart : _position;
        if (keep == 0)
        {
            return;
        }

        Array.Copy(_buffer, keep, _buffer, 0, _length - keep);
        _length -= keep;
        _position -= keep;
        _itemStart -= keep;
    }
}
