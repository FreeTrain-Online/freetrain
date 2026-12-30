"""Serializable instance fields of pinned ExAV classes, for P10-07a source-derived layouts.

Test-only; reads the pinned original-Git ExAV tree (`--source-root`, revision 883cf7d). For a
class this finds its declaration, its base classes and their instance fields, and orders them as
.NET Framework 2.0's `FormatterServices.GetSerializableMembers` does:

1. `type.GetFields(Instance | Public | NonPublic)`: the class's own fields in declaration order,
   then the public and protected fields it inherits, nearest base first;
2. for each base class up to (not including) `object`, nearest first,
   `base.GetFields(Instance | NonPublic)`: the base's own non-public fields, then the protected
   fields it inherits, each named `Base+field`;

leaving out `[NonSerialized]`, `static` and `const` fields. Field-like events
(`public event EventHandler x;`) are fields too. `tools/legacy-import/export-legacy-fixtures.py` uses it
to derive the member lists of types no sample holds and checks it against every
sample-measured type it also derives.

The parser is deliberately small: it strips comments, strings and preprocessor lines, tracks
braces, and reads declarations at class-body depth that end in `;`. It handles the declaration
forms of the pinned classes it is used for; an unparsed member makes the check fail.
"""
import re
import subprocess

REVISION = '883cf7d81cf49db25ff38cd3a25d0f140afe31a0'
MODIFIERS = {'public', 'private', 'protected', 'internal', 'readonly', 'static', 'const', 'volatile', 'new', 'override',
             'virtual', 'abstract', 'sealed', 'extern', 'unsafe', 'event'}
ACCESS = ('public', 'private', 'protected', 'internal')


# Serializable fields of the .NET Framework 2.0 library base classes the pinned classes extend
# (mscorlib reference source): CollectionBase keeps its ArrayList; Random its state.
LIBRARY_BASES = {
    'CollectionBase': [('list', 'ArrayList', 'private')],
    'Random': [('inext', 'int', 'private'), ('inextp', 'int', 'private'), ('SeedArray', 'int[]', 'private')],
}


class SourceError(ValueError):
    pass


def git_show(root, path):
    data = subprocess.run(['git', '-C', str(root), 'show', f'{REVISION}:{path}'], check=True, capture_output=True).stdout
    for encoding in ('utf-8-sig', 'cp932'):
        try:
            return data.decode(encoding)
        except UnicodeDecodeError:
            continue
    raise SourceError(f'cannot decode {path}')


def git_files(root, *paths):
    out = subprocess.run(['git', '-C', str(root), 'ls-tree', '-r', '--name-only', REVISION, '--', *paths],
                         check=True, capture_output=True, text=True).stdout
    return [line for line in out.splitlines() if line.endswith('.cs')]


def strip(text):
    """Comments, strings, chars and preprocessor lines blanked (newlines kept)."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if text.startswith('//', i):
            j = text.find('\n', i)
            j = n if j < 0 else j
            out.append(' ' * (j - i))
            i = j
        elif text.startswith('/*', i):
            j = text.find('*/', i + 2)
            j = n if j < 0 else j + 2
            out.append(re.sub(r'[^\n]', ' ', text[i:j]))
            i = j
        elif text.startswith('@"', i):
            j = i + 2
            while j < n:
                if text[j] == '"' and text.startswith('""', j):
                    j += 2
                elif text[j] == '"':
                    break
                else:
                    j += 1
            out.append('""' + re.sub(r'[^\n]', ' ', text[i + 2:j]))
            i = j + 1
        elif c in '"\'':
            j = i + 1
            while j < n and text[j] != c:
                j += 2 if text[j] == '\\' else 1
            out.append(c + ' ' * (j - i - 1) + c)
            i = j + 1
        else:
            out.append(c)
            i += 1
    lines = ''.join(out).split('\n')
    return '\n'.join('' if line.lstrip().startswith('#') else line for line in lines)


class Field:
    def __init__(self, name, type_text, access, attributes, line):
        self.name, self.type_text, self.access, self.attributes, self.line = name, type_text, access, attributes, line

    @property
    def non_serialized(self):
        return any(re.search(r'\bNonSerialized\b', a) for a in self.attributes)

    def __repr__(self):
        return f'{self.access} {self.type_text} {self.name} (line {self.line})'


class ClassDecl:
    def __init__(self, name, outer, bases, fields, path, line, namespace):
        self.name, self.outer, self.bases, self.fields = name, outer, bases, fields
        self.path, self.line, self.namespace = path, line, namespace

    @property
    def full_name(self):
        nested = '+'.join(self.outer + [self.name])
        return f'{self.namespace}.{nested}' if self.namespace else nested


def parse(text, path):
    """Every class and struct of one file with its instance fields."""
    src = strip(text)
    classes = []
    stack = []      # (kind, ClassDecl|None, depth)
    namespaces = []
    depth = 0
    statement = ''
    attributes = []
    line_of = []
    line = 1
    i = 0
    pending = None
    while i < len(src):
        c = src[i]
        if c == '\n':
            line += 1
        if c == '{':
            head = statement.strip()
            m = re.search(r'\b(class|struct|interface|enum)\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?:<[^>]*>)?\s*(?::\s*([^{]*))?$', head)
            n = re.search(r'\bnamespace\s+([A-Za-z0-9_.]+)\s*$', head)
            if m and m.group(1) in ('class', 'struct'):
                outer = [d.name for k, d, _ in stack if k == 'class']
                bases = [b.strip() for b in (m.group(3) or '').split(',') if b.strip()]
                decl = ClassDecl(m.group(2), outer, bases, [], path, line, '.'.join(namespaces))
                classes.append(decl)
                stack.append(('class', decl, depth))
            elif m:
                stack.append(('other', None, depth))
            elif n:
                namespaces.append(n.group(1))
                stack.append(('namespace', None, depth))
            else:
                stack.append(('block', None, depth))
            depth += 1
            statement, attributes = '', []
        elif c == '}':
            depth -= 1
            kind, _, _ = stack.pop()
            if kind == 'namespace':
                namespaces.pop()
            statement, attributes = '', []
        elif c == ';':
            if stack and stack[-1][0] == 'class' and stack[-1][2] == depth - 1:
                field = _field(statement, attributes, line)
                if field:
                    stack[-1][1].fields.append(field)
            statement, attributes = '', []
        elif c == ']' and stack and stack[-1][0] == 'class' and statement.strip().startswith('[') and statement.count('[') == statement.count(']') + 1:
            attributes.append(statement.strip() + ']')
            statement = ''
        else:
            statement += c
        i += 1
    return classes


def _field(statement, attributes, line):
    text = ' '.join(statement.split())
    if not text or '(' in text.split('=')[0] or text.startswith(('using ', 'delegate ')) or '=>' in text:
        return None
    words = text.split('=')[0].strip()
    if re.search(r'\b(static|const|abstract)\b', words):
        # Statics and consts are not instance fields; an abstract event has no backing field.
        return None
    tokens = words.split()
    mods = []
    while tokens and tokens[0] in MODIFIERS:
        mods.append(tokens.pop(0))
    if len(tokens) < 2:
        return None
    rest = ' '.join(tokens)
    m = re.match(r'^(.+?)\s+([A-Za-z_][A-Za-z0-9_]*(?:\s*,\s*[A-Za-z_][A-Za-z0-9_]*)*)$', rest)
    if not m:
        raise SourceError(f'unparsed member at line {line}: {text}')
    access = next((a for a in mods if a in ACCESS), 'private')
    if 'protected' in mods:
        access = 'protected'
    if 'event' in mods:
        # A field-like event is backed by a private field of the same name.
        access = 'private'
    names = [n.strip() for n in m.group(2).split(',')]
    return [Field(n, m.group(1).replace(' ', ''), access, list(attributes), line) for n in names]


class SourceTree:
    """Class declarations of the pinned tree (core and plugins), by simple and full name."""

    def __init__(self, root, paths=('trunk/core', 'trunk/plugins')):
        self.root = root
        self.by_full = {}
        self.by_simple = {}
        self.blobs = {}
        for path in git_files(root, *paths):
            try:
                text = git_show(root, path)
            except SourceError:
                continue
            for decl in parse(text, path):
                decl.fields = [f for group in decl.fields for f in (group if isinstance(group, list) else [group])]
                self.by_full.setdefault(decl.full_name, []).append(decl)
                self.by_simple.setdefault(decl.name, []).append(decl)

    def find(self, full_name, prefer=None):
        found = self.by_full.get(full_name, [])
        if prefer:
            found = [d for d in found if d.path.startswith(prefer)] or found
        # The 2008 project files compile the same sources; keep distinct declarations only.
        distinct = {(d.path, d.line): d for d in found}
        if len(distinct) != 1:
            raise SourceError(f'{full_name}: {len(distinct)} declarations {sorted(distinct)}')
        return next(iter(distinct.values()))

    def base_of(self, decl):
        """The base class declaration, or None for object or a library base (interfaces are skipped)."""
        for base in decl.bases:
            simple = base.split('.')[-1].split('<')[0]
            candidates = self.by_simple.get(simple, [])
            classes = {(d.path, d.line): d for d in candidates}
            if not classes:
                if simple in LIBRARY_BASES:
                    return ClassDecl(simple, [], [], [Field(n, t, a, [], 0) for n, t, a in LIBRARY_BASES[simple]], '(mscorlib)', 0, 'System')
                continue
            if len(classes) == 1:
                return next(iter(classes.values()))
            # A nested base name: a class nested in an enclosing class or in one of its bases.
            if decl.outer:
                scopes = []
                for depth in range(len(decl.outer), 0, -1):
                    enclosing = (f'{decl.namespace}.' if decl.namespace else '') + '+'.join(decl.outer[:depth])
                    for e in self.by_full.get(enclosing, [])[:1]:
                        scope = e
                        while scope is not None:
                            scopes.append(scope.full_name)
                            scope = self.base_of(scope)
                nested = [d for d in classes.values() if d.outer and d.full_name.rsplit('+', 1)[0] in scopes]
                if nested:
                    return min(nested, key=lambda d: scopes.index(d.full_name.rsplit('+', 1)[0]))
            # Prefer the declaration in the same namespace, then in core.
            same = [d for d in classes.values() if d.namespace == decl.namespace and not d.outer]
            if len(same) == 1:
                return same[0]
            core = [d for d in classes.values() if d.path.startswith('trunk/core/') and not d.outer]
            if len(core) == 1:
                return core[0]
            raise SourceError(f'{decl.full_name}: ambiguous base {base}')
        return None

    def chain(self, full_name, prefer=None):
        decl = self.find(full_name, prefer)
        chain = [decl]
        while (base := self.base_of(chain[-1])) is not None:
            chain.append(base)
        return chain

    def members(self, full_name, prefer=None):
        """(member name, Field, declaring class) in BinaryFormatter order."""
        chain = self.chain(full_name, prefer)

        def own(decl):
            return [f for f in decl.fields if not f.non_serialized]

        def inherited_visible(start):
            # Public and protected fields inherited from start's bases, nearest first.
            result = []
            for decl in chain[start + 1:]:
                result.extend(f for f in own(decl) if f.access in ('public', 'protected', 'internal'))
            return result

        out = [(f.name, f, chain[0]) for f in own(chain[0])]
        out += [(f.name, f, d) for d in chain[1:] for f in own(d) if f.access in ('public', 'protected', 'internal')]
        for index, decl in enumerate(chain[1:], start=1):
            prefix = decl.name + '+'
            local = [f for f in own(decl) if f.access != 'public']
            local += [f for f in inherited_visible(index) if f.access in ('protected', 'internal')]
            out += [(prefix + f.name, f, decl) for f in local]
        return out
