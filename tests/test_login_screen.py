import unittest
import xml.etree.ElementTree as ET

from game_update import PACKAGE
from maa_run import shows_login_prompt


def node(text="", **attributes):
    return ET.Element("node", {"package": PACKAGE, "text": text, **attributes})


def screen(*controls, package=PACKAGE):
    hierarchy = ET.Element("hierarchy")
    ET.SubElement(hierarchy, "node", package=package).extend(controls)
    return ET.tostring(hierarchy, encoding="utf-8") + b"\nUI hierchary dumped to: /proc/self/fd/1"


def sms_form(title="登录"):
    return [node(title), node(**{"class": "android.widget.EditText"}), node(**{"content-desc": "获取验证码"})]


class LoginScreenTests(unittest.TestCase):
    def test_explicit_expiry_and_credential_forms(self):
        for title, controls in (
            ("expired", [node("您的登录状态已过期，请重新登录。")]),
            ("sms", sms_form()),
            ("password", [node("密码登录"), node(**{"class": "android.widget.EditText", "password": "true"})]),
            ("new device", sms_form("新设备验证")),
        ):
            with self.subTest(title=title):
                self.assertTrue(shows_login_prompt(screen(*controls)))

    def test_title_screen_and_unreadable_ui(self):
        self.assertFalse(shows_login_prompt(screen(node("开始唤醒"), node("登录"))))
        self.assertFalse(shows_login_prompt(b"<hierarchy><node>"))

    def test_outage_notice_overrides_visible_login_form(self):
        for notice in ("服务器正在维护", "网络连接失败"):
            with self.subTest(notice=notice):
                self.assertFalse(shows_login_prompt(screen(*sms_form(), node(notice))))

    def test_foreign_window_and_hidden_subtree(self):
        self.assertFalse(shows_login_prompt(screen(*sms_form(), package="com.example.other")))
        hidden = node(**{"visible-to-user": "false"})
        hidden.extend(sms_form())
        self.assertFalse(shows_login_prompt(screen(hidden)))
