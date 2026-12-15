"""Only untouched upstream documentation is eligible for automatic merges."""
import argparse
import json
from pathlib import Path, PurePosixPath
import subprocess


def git(*args):
    return subprocess.check_output(['git', *args], text=True).strip()


def paths(before, after):
    return set(filter(None, subprocess.check_output(['git', 'diff', '--name-only', '--no-renames', '-z', before, after]).decode().split('\0')))


def classify(base, upstream, head):
    base, upstream, head = [git('rev-parse', f'{ref}^{{commit}}') for ref in (base, upstream, head)]
    common = git('merge-base', base, upstream)
    changed = paths(common, upstream) | paths(base, head)
    customized = paths(common, base)
    reasons, accepted = [], []
    expected = subprocess.run(['git', 'merge-tree', '--write-tree', base, upstream], text=True, capture_output=True)
    trees = expected.stdout.splitlines()
    if expected.returncode or not trees or trees[0] != git('rev-parse', f'{head}^{{tree}}'):
        reasons.append('Proposed tree differs from the clean merge of recorded branch tips.')
    for path in sorted(changed):
        modes = [git('ls-tree', ref, '--', path).split(' ', 1)[0] for ref in (common, upstream, base, head)]
        if any(mode and mode != '100644' for mode in modes):
            reasons.append(f'{path}: special file mode requires review.')
        elif path in customized:
            reasons.append(f'{path}: fork customization requires review.')
        elif path.startswith('docs/') and PurePosixPath(path).suffix == '.md':
            accepted.append(f'{path}: untouched documentation only.')
        else:
            reasons.append(f'{path}: source, dependency, configuration, automation or unknown change requires review.')
    if not changed:
        reasons.append('No incoming changes to merge.')
    return dict(base=base, upstream=upstream, head=head, routine=not reasons, changed_paths=sorted(changed), accepted=accepted, reasons=reasons)


def report(policy):
    decision = 'Routine: eligible for automatic merge after all checks pass.' if policy['routine'] else 'Manual review required; automatic merge is disabled.'
    lines = [decision, '', 'Checks: build, configuration regressions, policy regressions and release-package validation.',
             'Routine automatic merges queue a validated, versioned release. Sensitive updates remain manual.', '', f"Validated base: `{policy['base']}`",
             f"Proposed head: `{policy['head']}`", '', 'Changed files:']
    lines.extend(f'- `{path}`' for path in policy['changed_paths'])
    if policy.get('accepted'):
        lines.extend(['', 'Automatic review evidence:'])
        lines.extend(f'- {entry}' for entry in policy['accepted'])
    if policy['reasons']:
        lines.extend(['', 'Reasons for manual review:'])
        lines.extend(f'- {reason}' for reason in policy['reasons'])
    if policy['routine']:
        receipt = {key: policy[key] for key in ['base', 'upstream', 'head']}
        lines.extend(['', '<!-- routine-release:' + json.dumps(receipt) + ' -->'])
    return '\n'.join(lines) + '\n'


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--base', required=True)
    parser.add_argument('--upstream', required=True)
    parser.add_argument('--head', default='HEAD')
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    policy = classify(args.base, args.upstream, args.head)
    Path(args.output).write_text(json.dumps(policy, indent=2) + '\n', encoding='utf-8')
    Path(args.output + '.md').write_text(report(policy), encoding='utf-8')
    print(report(policy))
