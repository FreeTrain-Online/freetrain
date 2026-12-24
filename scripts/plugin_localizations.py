"""Read presentation-only translations embedded in a plugin manifest."""
import re

FIELDS = {'title', 'author', 'name', 'group', 'subgroup', 'design', 'description', 'company', 'type'}
LOCALE = re.compile(r'^[a-z]{2,3}(?:-[A-Za-z0-9]{2,8})*$')


def read(manifest, owner):
    blocks = manifest.findall('localizations')
    if len(blocks) > 1:
        raise ValueError(f'{owner}: duplicate localizations')
    if not blocks:
        return None
    block = blocks[0]
    if block.attrib != {'schemaVersion': '1', 'sourceLocale': 'en'}:
        raise ValueError(f'{owner}: unsupported localization schema')
    contributions = {node.get('id'): node for node in manifest.findall('contribution')}
    result = {'sourceLocale': 'en', 'locales': {}}
    for locale in block:
        lang = locale.get('lang')
        if locale.tag != 'locale' or set(locale.attrib) != {'lang'} or not lang or not LOCALE.fullmatch(lang) or lang in result['locales'] or lang == 'en':
            raise ValueError(f'{owner}: invalid or duplicate locale {lang}')
        entries = {}
        for item in locale:
            field, contribution = item.get('field'), item.get('contribution')
            if item.tag != 'text' or field not in FIELDS or len(item) or set(item.attrib) != ({'field', 'source', 'contribution'} if contribution else {'field', 'source'}):
                raise ValueError(f'{owner}: invalid localization text')
            if contribution:
                if contribution not in contributions:
                    raise ValueError(f'{owner}: invalid localization target {contribution}/{field}')
                node = contributions[contribution]
            else:
                if field not in ('title', 'author', 'description'):
                    raise ValueError(f'{owner}: contribution required for {field}')
                node = manifest
            originals = node.findall(field)
            # Legacy loaders use the first direct field when a manifest repeats it.
            original = (originals[0].text or '') if originals else None
            if original is None or original.strip() != item.get('source') or not (item.text or '').strip():
                raise ValueError(f'{owner}: stale or empty localization {contribution}/{field}')
            key = f'{contribution}/{field}' if contribution else field
            if key in entries:
                raise ValueError(f'{owner}: duplicate localization {lang}/{key}')
            entries[key] = {'source': original.strip(), 'text': item.text.strip()}
        result['locales'][lang] = entries
    return result


def catalog_views(catalog):
    """Compatibility views for historical delivery reconciliations, derived from XML."""
    content = {}
    plugins = {}
    by_id = {plugin['id']: plugin for plugin in catalog['plugins']}
    for plugin_id, block in catalog['localizations'].items():
        japanese = block['locales'].get('ja', {})
        plugin = by_id.get(plugin_id, {})
        plugins[plugin_id] = {}
        for field in ('title', 'author'):
            entry = japanese.get(field)
            original = entry['text'] if entry else plugin.get(field, '')
            english = entry['source'] if entry else original
            if entry or not re.search(r'[\u3040-\u30ff\u3400-\u9fff]', original):
                plugins[plugin_id][field] = {'original': original, 'text': english}
        for key, entry in japanese.items():
            if '/' in key:
                content[f'{plugin_id}/{key}'] = {'text': entry['source'], 'status': 'reviewed-with-feature'}
    return {'locale': 'en', 'entries': content}, plugins
