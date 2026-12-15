import importlib.util
from pathlib import Path
import subprocess
import tempfile
import unittest
import os
import sys
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from upstream_policy import classify

class PolicyTests(unittest.TestCase):
    def test_clean_documentation_and_sensitive_source(self):
        previous = os.getcwd()
        with tempfile.TemporaryDirectory() as folder:
            try:
                os.chdir(folder)
                def git(*args):
                    return subprocess.check_output(['git', *args], text=True, stderr=subprocess.DEVNULL).strip()
                git('init'); git('config','user.name','Test'); git('config','user.email','test@example.invalid')
                Path('docs').mkdir(); Path('docs/help.md').write_text('old'); Path('source.cs').write_text('old')
                git('add','.'); git('commit','-m','base'); common=git('rev-parse','HEAD')
                git('checkout','-b','fork'); Path('aether.cs').write_text('custom'); git('add','.'); git('commit','-m','fork'); base=git('rev-parse','HEAD')
                git('checkout','-b','upstream',common); Path('docs/help.md').write_text('new'); git('commit','-am','docs'); upstream=git('rev-parse','HEAD')
                git('checkout','fork'); git('merge','--no-edit',upstream)
                self.assertTrue(classify(base,upstream,'HEAD')['routine'])
                git('checkout','upstream'); Path('source.cs').write_text('new'); git('commit','-am','source'); upstream=git('rev-parse','HEAD')
                git('checkout','fork'); git('merge','--no-edit',upstream)
                self.assertFalse(classify(base,upstream,'HEAD')['routine'])
                Path('extra').write_text('unreviewed'); git('add','.'); git('commit','-m','extra')
                self.assertFalse(classify(base,upstream,'HEAD')['routine'])
            finally:
                os.chdir(previous)
