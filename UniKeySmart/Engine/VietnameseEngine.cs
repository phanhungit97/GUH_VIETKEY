using System;
using System.Collections.Generic;
using System.Text;
using UniKeySmart.Models;

namespace UniKeySmart.Engine;

public readonly record struct EngineResult(bool Handled, int BackspacesToSend, string TextToInsert);

public class VietnameseEngine
{
    private enum VowelMod
    {
        None = 0,
        Circumflex = 1, // ^ : â, ê, ô
        Breve = 2,      // ˘ : ă
        Horn = 3        // ̛ : ơ, ư
    }

    private enum ToneMark
    {
        None = 0,
        Acute = 1,      // sắc (s / 1)
        Grave = 2,      // huyền (f / 2)
        HookAbove = 3,  // hỏi (r / 3)
        Tilde = 4,      // ngã (x / 4)
        DotBelow = 5    // nặng (j / 5)
    }

    private sealed class CharNode
    {
        public char BaseChar { get; set; } // lowercase base: 'a'..'z' or other
        public bool IsUpper { get; set; }
        public bool IsDStroke { get; set; } // đ / Đ
        public bool IsStandaloneW { get; set; } // w -> ư
        public VowelMod Mod { get; set; }
        public ToneMark Tone { get; set; }

        public char ToUnicodeChar()
        {
            if (IsDStroke && BaseChar == 'd')
            {
                return IsUpper ? 'Đ' : 'đ';
            }

            char lower = LookupVowel(BaseChar, Mod, Tone);
            if (lower == '\0')
            {
                lower = BaseChar;
            }

            return IsUpper ? char.ToUpperInvariant(lower) : lower;
        }
    }

    private readonly List<CharNode> _word = new();
    private bool _wordEscaped; // true when user undoes a transformation in current word
    private ToneMark? _lastRemovedTone;

    public InputMethod InputMethod { get; set; } = InputMethod.Telex;
    public ToneStyle ToneStyle { get; set; } = ToneStyle.Modern;

    public string CurrentWordText
    {
        get
        {
            var sb = new StringBuilder(_word.Count);
            foreach (var node in _word)
            {
                sb.Append(node.ToUnicodeChar());
            }
            return sb.ToString();
        }
    }

    public void Reset()
    {
        _word.Clear();
        _wordEscaped = false;
        _lastRemovedTone = null;
    }

    public bool ProcessBackspace()
    {
        if (_word.Count > 0)
        {
            _word.RemoveAt(_word.Count - 1);
            if (_word.Count == 0)
            {
                _wordEscaped = false;
                _lastRemovedTone = null;
            }
        }
        return false; // let OS handle backspace
    }

    public EngineResult ProcessChar(char ch)
    {
        if (!IsWordChar(ch))
        {
            Reset();
            return new EngineResult(false, 0, string.Empty);
        }

        string oldText = CurrentWordText;
        char lower = char.ToLowerInvariant(ch);
        bool isUpper = char.IsUpper(ch);

        if (_wordEscaped)
        {
            AppendLiteral(lower, isUpper);
            return new EngineResult(false, 0, string.Empty);
        }

        bool transformed = InputMethod == InputMethod.Telex
            ? TryProcessTelex(lower, isUpper)
            : TryProcessVni(lower, isUpper);

        if (!transformed)
        {
            // Regular character, just append to buffer and let OS type it
            if (char.IsLetter(ch))
            {
                AppendLiteral(lower, isUpper);
                // Re-evaluate tone placement if we already had a tone in the word (e.g. "hóa" + "n" -> "hoán", "thuận")
                if (HasAnyTone())
                {
                    RebalanceTonePlacement();
                    string newText = CurrentWordText;
                    if (!string.Equals(oldText + ch, newText, StringComparison.Ordinal))
                    {
                        return ComputeDiff(oldText, newText);
                    }
                }
            }
            else
            {
                // Digits in Telex mode break/append as normal
                AppendLiteral(lower, isUpper);
            }

            return new EngineResult(false, 0, string.Empty);
        }

        string updatedText = CurrentWordText;
        return ComputeDiff(oldText, updatedText);
    }

    private static bool IsWordChar(char ch)
    {
        return char.IsLetterOrDigit(ch);
    }

    private void AppendLiteral(char lower, bool isUpper)
    {
        _word.Add(new CharNode
        {
            BaseChar = lower,
            IsUpper = isUpper,
            IsDStroke = false,
            Mod = VowelMod.None,
            Tone = ToneMark.None
        });
    }

    private static EngineResult ComputeDiff(string oldText, string newText)
    {
        int prefix = 0;
        int minLen = Math.Min(oldText.Length, newText.Length);
        while (prefix < minLen && oldText[prefix] == newText[prefix])
        {
            prefix++;
        }

        int backspaces = oldText.Length - prefix;
        string toInsert = newText.Substring(prefix);
        return new EngineResult(true, backspaces, toInsert);
    }

    private bool TryProcessTelex(char lower, bool isUpper)
    {
        // 1. Tone marks: s, f, r, x, j, z
        ToneMark? tone = lower switch
        {
            's' => ToneMark.Acute,
            'f' => ToneMark.Grave,
            'r' => ToneMark.HookAbove,
            'x' => ToneMark.Tilde,
            'j' => ToneMark.DotBelow,
            'z' => ToneMark.None,
            _ => null
        };

        if (tone.HasValue)
        {
            return ApplyOrUndoTone(tone.Value, lower, isUpper);
        }

        // 2. 'dd' -> 'đ'
        if (lower == 'd')
        {
            return ApplyOrUndoDStroke(lower, isUpper);
        }

        // 3. Circumflex: aa -> â, ee -> ê, oo -> ô
        if (lower is 'a' or 'e' or 'o')
        {
            if (ApplyOrUndoCircumflex(lower, isUpper))
            {
                return true;
            }
        }

        // 4. Horn / Breve: w -> ă, ơ, ư (or standalone w -> ư)
        if (lower == 'w')
        {
            return ApplyOrUndoTelexW(isUpper);
        }

        return false;
    }

    private bool TryProcessVni(char lower, bool isUpper)
    {
        // 1..5 tone marks, 0 remove tone
        ToneMark? tone = lower switch
        {
            '1' => ToneMark.Acute,
            '2' => ToneMark.Grave,
            '3' => ToneMark.HookAbove,
            '4' => ToneMark.Tilde,
            '5' => ToneMark.DotBelow,
            '0' => ToneMark.None,
            _ => null
        };

        if (tone.HasValue)
        {
            return ApplyOrUndoTone(tone.Value, lower, isUpper);
        }

        // 6: circumflex (a->â, e->ê, o->ô)
        if (lower == '6')
        {
            return ApplyOrUndoVniCircumflex(lower);
        }

        // 7: horn (o->ơ, u->ư, uo->ươ)
        if (lower == '7')
        {
            return ApplyOrUndoHorn(lower, isUpper, allowStandaloneW: false);
        }

        // 8: breve (a->ă)
        if (lower == '8')
        {
            return ApplyOrUndoBreve(lower);
        }

        // 9: đ
        if (lower == '9')
        {
            return ApplyOrUndoDStroke(lower, isUpper);
        }

        return false;
    }

    private bool ApplyOrUndoDStroke(char keyChar, bool isUpper)
    {
        // Find a 'd' in the word (typically at index 0, or last 'd')
        for (int i = _word.Count - 1; i >= 0; i--)
        {
            if (_word[i].BaseChar == 'd')
            {
                if (_word[i].IsDStroke)
                {
                    // Undo đ -> d + keyChar
                    _word[i].IsDStroke = false;
                    AppendLiteral(keyChar, isUpper);
                    _wordEscaped = true;
                    return true;
                }
                else
                {
                    _word[i].IsDStroke = true;
                    return true;
                }
            }
        }
        return false;
    }

    private bool ApplyOrUndoCircumflex(char vowelChar, bool isUpper)
    {
        for (int i = _word.Count - 1; i >= 0; i--)
        {
            if (_word[i].BaseChar == vowelChar)
            {
                if (_word[i].Mod == VowelMod.Circumflex)
                {
                    // Undo â -> a + a
                    _word[i].Mod = VowelMod.None;
                    AppendLiteral(vowelChar, isUpper);
                    _wordEscaped = true;
                    return true;
                }
                if (_word[i].Mod == VowelMod.None)
                {
                    _word[i].Mod = VowelMod.Circumflex;
                    RebalanceTonePlacement();
                    return true;
                }
            }
        }
        return false;
    }

    private bool ApplyOrUndoVniCircumflex(char keyChar)
    {
        for (int i = _word.Count - 1; i >= 0; i--)
        {
            if (_word[i].BaseChar is 'a' or 'e' or 'o')
            {
                if (_word[i].Mod == VowelMod.Circumflex)
                {
                    _word[i].Mod = VowelMod.None;
                    AppendLiteral(keyChar, false);
                    _wordEscaped = true;
                    return true;
                }
                if (_word[i].Mod == VowelMod.None)
                {
                    _word[i].Mod = VowelMod.Circumflex;
                    RebalanceTonePlacement();
                    return true;
                }
            }
        }
        return false;
    }

    private bool ApplyOrUndoBreve(char keyChar)
    {
        for (int i = _word.Count - 1; i >= 0; i--)
        {
            if (_word[i].BaseChar == 'a')
            {
                if (_word[i].Mod == VowelMod.Breve)
                {
                    _word[i].Mod = VowelMod.None;
                    AppendLiteral(keyChar, false);
                    _wordEscaped = true;
                    return true;
                }
                if (_word[i].Mod == VowelMod.None)
                {
                    _word[i].Mod = VowelMod.Breve;
                    RebalanceTonePlacement();
                    return true;
                }
            }
        }
        return false;
    }

    private bool ApplyOrUndoTelexW(bool isUpper)
    {
        // Check for "uo" cluster -> "ươ" (or undo "ươ" -> "uo" + 'w')
        if (TryHandleUoHorn('w', isUpper))
        {
            return true;
        }

        // Check existing a/o/u from right to left
        for (int i = _word.Count - 1; i >= 0; i--)
        {
            var node = _word[i];
            if (node.BaseChar == 'a')
            {
                if (node.Mod == VowelMod.Breve)
                {
                    node.Mod = VowelMod.None;
                    AppendLiteral('w', isUpper);
                    _wordEscaped = true;
                    return true;
                }
                if (node.Mod == VowelMod.None)
                {
                    node.Mod = VowelMod.Breve;
                    RebalanceTonePlacement();
                    return true;
                }
            }
            else if (node.BaseChar is 'o' or 'u')
            {
                // Skip 'u' in "qu" onset when another vowel follows
                if (node.BaseChar == 'u' && IsQuOnset(i))
                {
                    continue;
                }

                if (node.Mod == VowelMod.Horn)
                {
                    if (node.IsStandaloneW)
                    {
                        _word.RemoveAt(i);
                        AppendLiteral('w', isUpper);
                        _wordEscaped = true;
                        return true;
                    }
                    node.Mod = VowelMod.None;
                    AppendLiteral('w', isUpper);
                    _wordEscaped = true;
                    return true;
                }
                if (node.Mod == VowelMod.None)
                {
                    node.Mod = VowelMod.Horn;
                    RebalanceTonePlacement();
                    return true;
                }
            }
        }

        // Standalone 'w' -> 'ư' (e.g. "w" -> "ư", "tw" -> "tư")
        // Only if there are no vowels yet or at start of word
        _word.Add(new CharNode
        {
            BaseChar = 'u',
            IsUpper = isUpper,
            IsStandaloneW = true,
            Mod = VowelMod.Horn,
            Tone = ToneMark.None
        });
        return true;
    }

    private bool ApplyOrUndoHorn(char keyChar, bool isUpper, bool allowStandaloneW)
    {
        if (TryHandleUoHorn(keyChar, isUpper))
        {
            return true;
        }

        for (int i = _word.Count - 1; i >= 0; i--)
        {
            var node = _word[i];
            if (node.BaseChar is 'o' or 'u')
            {
                if (node.BaseChar == 'u' && IsQuOnset(i))
                {
                    continue;
                }

                if (node.Mod == VowelMod.Horn)
                {
                    node.Mod = VowelMod.None;
                    AppendLiteral(keyChar, isUpper);
                    _wordEscaped = true;
                    return true;
                }
                if (node.Mod == VowelMod.None)
                {
                    node.Mod = VowelMod.Horn;
                    RebalanceTonePlacement();
                    return true;
                }
            }
        }

        return false;
    }

    private bool TryHandleUoHorn(char keyChar, bool isUpper)
    {
        for (int i = 0; i < _word.Count - 1; i++)
        {
            if (_word[i].BaseChar == 'u' && _word[i + 1].BaseChar == 'o' && !IsQuOnset(i))
            {
                if (_word[i].Mod == VowelMod.Horn && _word[i + 1].Mod == VowelMod.Horn)
                {
                    // Undo ươ -> uo + keyChar
                    _word[i].Mod = VowelMod.None;
                    _word[i + 1].Mod = VowelMod.None;
                    AppendLiteral(keyChar, isUpper);
                    _wordEscaped = true;
                    return true;
                }

                if (_word[i].Mod == VowelMod.None && _word[i + 1].Mod == VowelMod.None)
                {
                    _word[i].Mod = VowelMod.Horn;
                    _word[i + 1].Mod = VowelMod.Horn;
                    RebalanceTonePlacement();
                    return true;
                }
            }
        }
        return false;
    }

    private bool ApplyOrUndoTone(ToneMark tone, char keyChar, bool isUpper)
    {
        int targetIndex = FindToneTargetIndex();
        if (targetIndex < 0)
        {
            return false;
        }

        ToneMark existingTone = GetCurrentTone();

        if (tone == ToneMark.None) // z or 0: remove tone
        {
            if (existingTone != ToneMark.None)
            {
                ClearAllTones();
                _lastRemovedTone = tone;
                return true;
            }
            return false;
        }

        if (existingTone == tone)
        {
            // Double-press same tone key -> undo tone and append literal key
            ClearAllTones();
            AppendLiteral(keyChar, isUpper);
            _wordEscaped = true;
            return true;
        }

        ClearAllTones();
        _word[targetIndex].Tone = tone;
        return true;
    }

    private bool HasAnyTone()
    {
        foreach (var node in _word)
        {
            if (node.Tone != ToneMark.None) return true;
        }
        return false;
    }

    private ToneMark GetCurrentTone()
    {
        foreach (var node in _word)
        {
            if (node.Tone != ToneMark.None) return node.Tone;
        }
        return ToneMark.None;
    }

    private void ClearAllTones()
    {
        foreach (var node in _word)
        {
            node.Tone = ToneMark.None;
        }
    }

    private void RebalanceTonePlacement()
    {
        ToneMark existing = GetCurrentTone();
        if (existing == ToneMark.None) return;

        int target = FindToneTargetIndex();
        if (target >= 0)
        {
            ClearAllTones();
            _word[target].Tone = existing;
        }
    }

    private bool IsQuOnset(int uIndex)
    {
        if (uIndex == 1 && _word[0].BaseChar == 'q')
        {
            // "qu" followed by at least one vowel
            return _word.Count > 2 && IsVowel(_word[2].BaseChar);
        }
        return false;
    }

    private bool IsGiOnset(int iIndex)
    {
        if (iIndex == 1 && _word[0].BaseChar == 'g' && _word[1].BaseChar == 'i')
        {
            // "gi" followed by at least one vowel (e.g., "gia", "giếng", "giữ")
            return _word.Count > 2 && IsVowel(_word[2].BaseChar);
        }
        return false;
    }

    private int FindToneTargetIndex()
    {
        var vowelIndices = new List<int>();
        for (int i = 0; i < _word.Count; i++)
        {
            if (!IsVowel(_word[i].BaseChar)) continue;
            if (_word[i].BaseChar == 'u' && IsQuOnset(i)) continue;
            if (_word[i].BaseChar == 'i' && IsGiOnset(i)) continue;
            vowelIndices.Add(i);
        }

        if (vowelIndices.Count == 0)
        {
            return -1;
        }

        if (vowelIndices.Count == 1)
        {
            return vowelIndices[0];
        }

        // Priority 1: If there is a vowel with Circumflex/Breve/Horn, put tone on it.
        // For "ươ", put tone on 'ơ' (the second one).
        int modifiedIndex = -1;
        foreach (int idx in vowelIndices)
        {
            if (_word[idx].Mod != VowelMod.None)
            {
                modifiedIndex = idx; // takes the last modified vowel (handles ươ -> ơ)
            }
        }
        if (modifiedIndex >= 0)
        {
            return modifiedIndex;
        }

        // Check if there is a trailing consonant (coda) after the last vowel
        int lastVowelIdx = vowelIndices[^1];
        bool hasCoda = lastVowelIdx < _word.Count - 1;

        if (vowelIndices.Count >= 3)
        {
            // 3-vowel cluster like oai, uye, ieu -> middle vowel
            return vowelIndices[1];
        }

        // Exactly 2 vowels
        if (hasCoda)
        {
            // e.g. hoán, toán, hoàng, thuyền -> 2nd vowel
            return vowelIndices[1];
        }

        // Open 2-vowel syllable (no coda)
        char v1 = _word[vowelIndices[0]].BaseChar;
        char v2 = _word[vowelIndices[1]].BaseChar;

        if ((v1 == 'o' && (v2 == 'a' || v2 == 'e')) || (v1 == 'u' && v2 == 'y'))
        {
            return ToneStyle == ToneStyle.Modern ? vowelIndices[1] : vowelIndices[0];
        }

        // Other open 2-vowel clusters (ai, ao, au, ay, ia, ua, ui, ...) -> 1st vowel
        return vowelIndices[0];
    }

    private static bool IsVowel(char c)
    {
        return c is 'a' or 'e' or 'i' or 'o' or 'u' or 'y';
    }

    private static char LookupVowel(char baseChar, VowelMod mod, ToneMark tone)
    {
        return (baseChar, mod, tone) switch
        {
            // a
            ('a', VowelMod.None, ToneMark.None) => 'a',
            ('a', VowelMod.None, ToneMark.Acute) => 'á',
            ('a', VowelMod.None, ToneMark.Grave) => 'à',
            ('a', VowelMod.None, ToneMark.HookAbove) => 'ả',
            ('a', VowelMod.None, ToneMark.Tilde) => 'ã',
            ('a', VowelMod.None, ToneMark.DotBelow) => 'ạ',

            // â
            ('a', VowelMod.Circumflex, ToneMark.None) => 'â',
            ('a', VowelMod.Circumflex, ToneMark.Acute) => 'ấ',
            ('a', VowelMod.Circumflex, ToneMark.Grave) => 'ầ',
            ('a', VowelMod.Circumflex, ToneMark.HookAbove) => 'ẩ',
            ('a', VowelMod.Circumflex, ToneMark.Tilde) => 'ẫ',
            ('a', VowelMod.Circumflex, ToneMark.DotBelow) => 'ậ',

            // ă
            ('a', VowelMod.Breve, ToneMark.None) => 'ă',
            ('a', VowelMod.Breve, ToneMark.Acute) => 'ắ',
            ('a', VowelMod.Breve, ToneMark.Grave) => 'ằ',
            ('a', VowelMod.Breve, ToneMark.HookAbove) => 'ẳ',
            ('a', VowelMod.Breve, ToneMark.Tilde) => 'ẵ',
            ('a', VowelMod.Breve, ToneMark.DotBelow) => 'ặ',

            // e
            ('e', VowelMod.None, ToneMark.None) => 'e',
            ('e', VowelMod.None, ToneMark.Acute) => 'é',
            ('e', VowelMod.None, ToneMark.Grave) => 'è',
            ('e', VowelMod.None, ToneMark.HookAbove) => 'ẻ',
            ('e', VowelMod.None, ToneMark.Tilde) => 'ẽ',
            ('e', VowelMod.None, ToneMark.DotBelow) => 'ẹ',

            // ê
            ('e', VowelMod.Circumflex, ToneMark.None) => 'ê',
            ('e', VowelMod.Circumflex, ToneMark.Acute) => 'ế',
            ('e', VowelMod.Circumflex, ToneMark.Grave) => 'ề',
            ('e', VowelMod.Circumflex, ToneMark.HookAbove) => 'ể',
            ('e', VowelMod.Circumflex, ToneMark.Tilde) => 'ễ',
            ('e', VowelMod.Circumflex, ToneMark.DotBelow) => 'ệ',

            // i
            ('i', VowelMod.None, ToneMark.None) => 'i',
            ('i', VowelMod.None, ToneMark.Acute) => 'í',
            ('i', VowelMod.None, ToneMark.Grave) => 'ì',
            ('i', VowelMod.None, ToneMark.HookAbove) => 'ỉ',
            ('i', VowelMod.None, ToneMark.Tilde) => 'ĩ',
            ('i', VowelMod.None, ToneMark.DotBelow) => 'ị',

            // o
            ('o', VowelMod.None, ToneMark.None) => 'o',
            ('o', VowelMod.None, ToneMark.Acute) => 'ó',
            ('o', VowelMod.None, ToneMark.Grave) => 'ò',
            ('o', VowelMod.None, ToneMark.HookAbove) => 'ỏ',
            ('o', VowelMod.None, ToneMark.Tilde) => 'õ',
            ('o', VowelMod.None, ToneMark.DotBelow) => 'ọ',

            // ô
            ('o', VowelMod.Circumflex, ToneMark.None) => 'ô',
            ('o', VowelMod.Circumflex, ToneMark.Acute) => 'ố',
            ('o', VowelMod.Circumflex, ToneMark.Grave) => 'ồ',
            ('o', VowelMod.Circumflex, ToneMark.HookAbove) => 'ổ',
            ('o', VowelMod.Circumflex, ToneMark.Tilde) => 'ỗ',
            ('o', VowelMod.Circumflex, ToneMark.DotBelow) => 'ộ',

            // ơ
            ('o', VowelMod.Horn, ToneMark.None) => 'ơ',
            ('o', VowelMod.Horn, ToneMark.Acute) => 'ớ',
            ('o', VowelMod.Horn, ToneMark.Grave) => 'ờ',
            ('o', VowelMod.Horn, ToneMark.HookAbove) => 'ở',
            ('o', VowelMod.Horn, ToneMark.Tilde) => 'ỡ',
            ('o', VowelMod.Horn, ToneMark.DotBelow) => 'ợ',

            // u
            ('u', VowelMod.None, ToneMark.None) => 'u',
            ('u', VowelMod.None, ToneMark.Acute) => 'ú',
            ('u', VowelMod.None, ToneMark.Grave) => 'ù',
            ('u', VowelMod.None, ToneMark.HookAbove) => 'ủ',
            ('u', VowelMod.None, ToneMark.Tilde) => 'ũ',
            ('u', VowelMod.None, ToneMark.DotBelow) => 'ụ',

            // ư
            ('u', VowelMod.Horn, ToneMark.None) => 'ư',
            ('u', VowelMod.Horn, ToneMark.Acute) => 'ứ',
            ('u', VowelMod.Horn, ToneMark.Grave) => 'ừ',
            ('u', VowelMod.Horn, ToneMark.HookAbove) => 'ử',
            ('u', VowelMod.Horn, ToneMark.Tilde) => 'ữ',
            ('u', VowelMod.Horn, ToneMark.DotBelow) => 'ự',

            // y
            ('y', VowelMod.None, ToneMark.None) => 'y',
            ('y', VowelMod.None, ToneMark.Acute) => 'ý',
            ('y', VowelMod.None, ToneMark.Grave) => 'ỳ',
            ('y', VowelMod.None, ToneMark.HookAbove) => 'ỷ',
            ('y', VowelMod.None, ToneMark.Tilde) => 'ỹ',
            ('y', VowelMod.None, ToneMark.DotBelow) => 'ỵ',

            _ => '\0'
        };
    }
}
