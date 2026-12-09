# 채팅 화면 (예정)

3단계 채팅 패널은 **플러그인 안의 WinForms 패널**(`plugin/AiCad.Plugin/src/Ui/ChatPanel.cs`)로 만들었다.

- 이유: AutoCAD 2023~2027(.NET 4.8 / 8 / 10)에서 추가 라이브러리 없이 똑같이 동작하고,
  AutoCAD가 이미 쓰는 WebView2와 버전 충돌할 위험이 없다.
- 나중에 디자인을 더 다듬어야 하면 이 폴더에 웹(HTML/JS) 화면을 만들고 WebView2로 바꾼다.
