"""Invert embedded plugin wording while preserving manifest formatting."""
import html
import re
from xml.etree import ElementTree as ET


def invert(data: bytes) -> bytes:
    text = data.decode('utf-8-sig')
    match = re.search(r'(?ms)^  <localizations\b.*?^  </localizations>', text)
    if not match:
        return data
    block = ET.fromstring(match.group())
    if block.get('sourceLocale') != 'ja' or len(block) != 1 or block[0].get('lang') != 'en':
        return data
    body = text[:match.start()]
    overlay = match.group()
    for item in block[0]:
        field, owner = item.get('field'), item.get('contribution')
        source, translated = item.get('source'), item.text
        if not field or source is None or translated is None:
            raise ValueError('Incomplete localization entry')
        if owner:
            opening = re.search(r'<contribution\b[^>]*\bid=["\']' + re.escape(owner) + r'["\'][^>]*>', body)
            if not opening:
                raise ValueError(f'Missing contribution {owner}')
            start = opening.end()
            end = body.find('</contribution>', start)
            if end < 0:
                raise ValueError(f'Unclosed contribution {owner}')
        else:
            start, end = 0, len(body)
        field_pattern = re.compile(r'(<'+re.escape(field)+r'(?:\s[^>]*)?>)(.*?)(</'+re.escape(field)+r'>)', re.S)
        field_match = next((candidate for candidate in field_pattern.finditer(body, start, end)
                            if html.unescape(candidate.group(2)).strip() == source), None)
        if field_match is None and field == 'group':
            # Some source manifests share group wording through a DTD entity.
            field_match = next((candidate for candidate in field_pattern.finditer(body)
                                if html.unescape(candidate.group(2)).strip() == source), None)
            if field_match is None and any(html.unescape(candidate.group(2)).strip() == translated for candidate in field_pattern.finditer(body)):
                pass
            elif field_match is None:
                raise ValueError(f'Stale source {owner}/{field}')
        elif field_match is None:
            raise ValueError(f'Stale source {owner}/{field}')
        if field_match is not None:
            a, b = field_match.span(2)
            body = body[:a] + html.escape(translated, quote=False) + body[b:]
        # Match the contribution as well when the same field occurs more than once.
        candidates = list(re.finditer(r'<text\b[^>]*>.*?</text>', overlay, re.S))
        entry = next((candidate for candidate in candidates if (node := ET.fromstring(candidate.group())).get('field') == field and node.get('contribution') == owner), None)
        if entry is None:
            raise ValueError(f'Missing overlay {owner}/{field}')
        raw = entry.group()
        replacement = re.sub(r'\bsource="[^"]*"', lambda m: 'source="'+html.escape(translated, quote=True)+'"', raw, count=1)
        replacement = re.sub(r'(?s)(>).*?(</text>)', lambda m: m.group(1)+html.escape(source, quote=False)+m.group(2), replacement, count=1)
        overlay = overlay[:entry.start()] + replacement + overlay[entry.end():]
    overlay = overlay.replace('sourceLocale="ja"', 'sourceLocale="en"', 1).replace('<locale lang="en">', '<locale lang="ja">', 1)
    result = body + overlay + text[match.end():]
    ET.fromstring(result)
    return result.encode('utf-8')


def apply_english_source(data: bytes, english_block: bytes) -> bytes:
    """Apply a maintained EN-source/JA-overlay block to pinned JA manifest bytes."""
    block = ET.fromstring(english_block)
    if block.get('sourceLocale') != 'en' or len(block) != 1 or block[0].get('lang') != 'ja':
        raise ValueError('Expected English source and Japanese localization')
    block.set('sourceLocale', 'ja')
    block[0].set('lang', 'en')
    for item in block[0]:
        english, japanese = item.get('source'), item.text
        item.set('source', japanese)
        item.text = english
    ET.indent(block, space='  ', level=1)
    legacy = b'  ' + ET.tostring(block, encoding='utf-8') + b'\n'
    close = re.search(br'</(?:plug-in|plugin)>\s*$', data)
    if not close:
        raise ValueError('Manifest root closing tag missing')
    return invert(data[:close.start()] + legacy + data[close.start():])
