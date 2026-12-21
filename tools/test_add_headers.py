"""Run: python3 -I tools/test_add_headers.py"""
import importlib.util
import os
import shutil
import tempfile
import unittest

_spec = importlib.util.spec_from_file_location(
    'add_headers', os.path.join(os.path.dirname(os.path.abspath(__file__)), 'add-headers.py'))
ah = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(ah)

CS = '// ' + ah.NOTE
XML = '<!-- ' + ah.NOTE + ' -->'


class AddHeaders(unittest.TestCase):
    def setUp(self):
        self.repo = tempfile.mkdtemp()

    def tearDown(self):
        shutil.rmtree(self.repo)

    def put(self, rel, text):
        full = os.path.join(self.repo, rel)
        os.makedirs(os.path.dirname(full), exist_ok=True)
        with open(full, 'w', encoding='utf-8', newline='') as f:
            f.write(text)

    def get(self, rel):
        with open(os.path.join(self.repo, rel), encoding='utf-8', newline='') as f:
            return f.read()

    def test_adds_to_cs_and_axaml(self):
        self.put('src/A/X.cs', 'namespace A;\n')
        self.put('tests/B/V.axaml', '<UserControl/>\n')
        self.assertEqual(sorted(ah.run(self.repo)), ['src/A/X.cs', 'tests/B/V.axaml'])
        self.assertEqual(self.get('src/A/X.cs'), CS + '\n\nnamespace A;\n')
        self.assertEqual(self.get('tests/B/V.axaml'), XML + '\n<UserControl/>\n')

    def test_second_run_changes_nothing(self):
        self.put('src/A/X.cs', 'namespace A;\n')
        self.put('src/A/V.axaml', '<?xml version="1.0"?>\n<Window/>\n')
        ah.run(self.repo)
        before = (self.get('src/A/X.cs'), self.get('src/A/V.axaml'))
        self.assertEqual(ah.run(self.repo), [])
        self.assertEqual(ah.run(self.repo, check=True), [])
        self.assertEqual((self.get('src/A/X.cs'), self.get('src/A/V.axaml')), before)

    def test_check_lists_but_does_not_write(self):
        self.put('src/A/X.cs', 'namespace A;\n')
        self.assertEqual(ah.run(self.repo, check=True), ['src/A/X.cs'])
        self.assertEqual(self.get('src/A/X.cs'), 'namespace A;\n')

    def test_after_xml_declaration_keeps_bom_and_crlf(self):
        self.put('src/V.axaml', '﻿<?xml version="1.0"?>\r\n<Window/>\r\n')
        self.put('src/X.cs', '﻿using System;\r\n')
        ah.run(self.repo)
        self.assertEqual(self.get('src/V.axaml'), '﻿<?xml version="1.0"?>\r\n' + XML + '\r\n<Window/>\r\n')
        self.assertEqual(self.get('src/X.cs'), '﻿' + CS + '\r\n\r\nusing System;\r\n')

    def test_skips_generated_build_output_and_other_files(self):
        for rel in ('src/A/obj/G.cs', 'src/A/bin/G.cs', 'tests/T/TestResults/G.cs', 'src/A/R.Designer.cs',
                    'src/A/V.g.cs', 'src/A/V.g.i.cs', 'src/A/Strings.resx', 'src/A/x.json', 'docs/D.cs'):
            self.put(rel, 'x\n')
        self.assertEqual(ah.run(self.repo), [])

    def test_skip_list(self):
        self.put('src/A/Grt.cs', 'x\n')
        ah.SKIP.add('src/A/Grt.cs')
        try:
            self.assertEqual(ah.run(self.repo), [])
        finally:
            ah.SKIP.discard('src/A/Grt.cs')


if __name__ == '__main__':
    unittest.main()
