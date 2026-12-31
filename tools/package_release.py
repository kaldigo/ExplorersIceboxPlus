"""Build a verified immutable stable package from declared SDK outputs."""
import argparse
import hashlib
import json
from pathlib import Path
import zipfile

ROOT = Path(__file__).resolve().parents[1]
NAME = 'ExplorersIcebox'
# Ice's published feed and installed manifest have distinct display names.
FEED_NAME = "Explorer's Icebox"
PACKAGE_NAME = "ExplorersIcebox'"
REPO = 'kaldigo/ExplorersIceboxPlus'


def package(tag):
    import re
    if not re.fullmatch(r'v\d+\.\d+\.\d+\.\d+', tag):
        raise ValueError('Invalid release tag')
    version = tag[1:]
    built = ROOT / 'ExplorersIcebox/bin/x64/Release'
    manifest = json.loads((built / (NAME + '.json')).read_text(encoding='utf-8-sig'))
    if manifest['Name'] != PACKAGE_NAME or manifest['AssemblyVersion'] != version or manifest['InternalName'] != NAME:
        raise ValueError('Built manifest version/identity differs from planned release')
    url = f'https://github.com/{REPO}/releases/download/{tag}/{NAME}.zip'
    manifest.update(DownloadLinkInstall=url, DownloadLinkUpdate=url, DownloadLinkTesting=url,
                    IsTestingExclusive=False, RepoUrl=f'https://github.com/{REPO}',
                    IconUrl=f'https://raw.githubusercontent.com/{REPO}/{tag}/assets/icon.png',
                    Changelog="Fixes false Island locked results for Wood Opal and other gatherable materials in Stockpile and Progression. Tool, movement and area requirements still apply.")
    # Use only the SDK packager's declared runtime output, excluding personal/build files.
    output = ROOT / 'artifacts'
    output.mkdir(exist_ok=True)
    archive = output / (NAME + '.zip')
    with zipfile.ZipFile(built / NAME / 'latest.zip') as source, zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED) as target:
        required = {NAME+'.dll', NAME+'.json','ECommons.dll','Pictomancy.dll','YamlDotNet.dll','SixLabors.ImageSharp.dll','KamiToolKit.dll'}
        if source.testzip() or not required.issubset(source.namelist()) or {'ExplorersIceboxPlus.dll', 'ExplorersIceboxPlus.json'}.intersection(source.namelist()):
            raise ValueError('Invalid SDK package or missing dependencies')
        for info in source.infolist():
            if info.is_dir() or info.filename == NAME + '.json':
                continue
            target.writestr(info.filename, source.read(info))
        target.writestr(NAME + '.json', json.dumps(manifest, indent=2))
        target.writestr('PLANNER.md', (ROOT / 'PLANNER.md').read_bytes())
        target.writestr('LICENSE.md', (ROOT / 'LICENSE.md').read_bytes())
        target.writestr('icon.png', (ROOT / 'assets/icon.png').read_bytes())
    (output / 'pluginmaster.json').write_text(json.dumps([dict(manifest, Name=FEED_NAME)], indent=2)+'\n',encoding='utf-8')
    (output / 'SHA256SUMS.txt').write_text(hashlib.sha256(archive.read_bytes()).hexdigest()+'  '+archive.name+'\n')
    print(archive)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--tag', required=True)
    package(parser.parse_args().tag)
