<script setup>
import { computed } from 'vue'
import { useData } from 'vitepress'

const { lang } = useData()
const localePrefix = () => (lang.value === 'en-US' ? '' : `/${lang.value}`)

const content = computed(() => {
  if (lang.value === 'zh-CN') {
    return {
      archTitle: '三进程隔离架构与运行模型',
      archSubtitle: '清晰划分权限边界，隔离底层索引、桌面界面与窗口挂钩',
      archLink: '阅读完整架构设计文档 →',
      proc1Role: 'SYSTEM 服务',
      proc1Name: 'Lertaro.Service',
      proc1Desc: '以 LocalSystem 权限在后台运行，读取 NTFS / ReFS 的 USN Journal 与 $MFT，监听 FAT32 / exFAT 变动，并通过命名管道提供只读索引查询。',
      proc2Role: '用户态前台',
      proc2Name: 'Lertaro.App',
      proc2Desc: '标准用户会话桌面程序，承载快速搜索浮窗、完整搜索窗口、设置中心、动作菜单与插件管理，不持有额外系统特权。',
      proc3Role: '窗口与钩子',
      proc3Name: 'Lertaro.Service --hook',
      proc3Desc: '独立辅助进程，负责低级全局键鼠监听与窗口适配。默认以普通用户权限运行；管理员账户可在设置中按需启用提权，以跨 UIPI 适配管理员窗口。',

      compatTitle: '系统兼容与生态支持',
      compatSubtitle: '面向 Windows 桌面工作流的集成与外部工具协作',
      osTitle: '🖥️ 操作系统支持',
      osDesc: '支持 Windows 10 与 Windows 11，提供原生 x64（Intel / AMD）与 ARM64（Windows on ARM）版本。',
      fmTitle: '📂 文件管理器挂载',
      fmDesc: '支持 Windows 文件资源管理器、Total Commander、Directory Opus、XYplorer、xplorer²、Files、OneCommander、Arke、tessoa 等工具。',
      toolsTitle: '🔌 生产力工具联动',
      toolsDesc: '按 Alt+P 使用内置预览面板（可选接入第三方 QuickLook），内置 LocalSend 局域网传输，并提供 Flow Launcher 社区插件桥接。',

      faqTitle: '常见问题与解答',
      faqSubtitle: '关于进程架构、系统服务、便携版与联网行为的说明',
      faqs: [
        {
          q: '为什么需要安装后台 Windows 服务？',
          a: '后台服务以 LocalSystem 权限读取 NTFS / ReFS 的 USN Journal 与 MFT，无需每次打开界面都弹出 UAC 确认，同时避免让前台 UI 进程持有不必要的系统特权。'
        },
        {
          q: 'Lertaro 与 Everything、Listary 的主要区别是什么？',
          a: 'Lertaro 将文件对话框集成、快速导航与模糊搜索，与后台 USN / MFT 索引、.NET 10 开源插件生态及内置磁盘空间分析整合在同一套工具中。'
        },
        {
          q: '便携版（Portable）与安装版（Installer）有什么区别？',
          a: '安装版由向导自动配置运行时与系统集成；便携版解压后运行，首次启动同样需要管理员确认以安装后台索引服务并锁定程序目录，卸载删除前需先运行 portable-cleanup.bat 清理服务。'
        },
        {
          q: '检索数据会上传到云端或产生遥测吗？',
          a: '不会。本地文件索引与检索完全离线运行，不包含遥测或统计上报。网页搜索、翻译与更新检查等功能按需联网，LocalSend 仅使用局域网。'
        }
      ],

      commTitle: '开源社区与参与贡献',
      commSubtitle: 'Lertaro 采用开源协议发布，欢迎参与代码贡献、插件开发与问题反馈',
      commGithubTitle: 'GitHub 源码仓库',
      commGithubDesc: '查看项目源代码、Release 发行版与提交历史',
      commIssuesTitle: '提交反馈与建议',
      commIssuesDesc: '遇到 Bug 或有新功能想法？欢迎提交 Issue 与讨论',
      commDevTitle: '插件开发指南',
      commDevDesc: '基于 .NET 10 SDK 编写你的第一个专属扩展插件',
      commDonateTitle: '赞助与支持',
      commDonateDesc: '如果 Lertaro 提升了你的工作效率，欢迎赞助支持'
    }
  } else if (lang.value === 'zh-HK' || lang.value === 'zh-TW') {
    return {
      archTitle: '三程序隔離架構與運行模型',
      archSubtitle: '清楚劃分權限邊界，隔離底層索引、桌面介面與視窗掛鉤',
      archLink: '閱讀完整架構設計文件 →',
      proc1Role: 'SYSTEM 服務',
      proc1Name: 'Lertaro.Service',
      proc1Desc: '以 LocalSystem 權限在背景執行，讀取 NTFS / ReFS 的 USN Journal 與 $MFT，監聽 FAT32 / exFAT 異動，並透過具名管道提供唯讀索引查詢。',
      proc2Role: '使用者態前景',
      proc2Name: 'Lertaro.App',
      proc2Desc: '標準使用者工作階段桌面程式，承載快速搜尋浮動視窗、完整搜尋視窗、設定中心、動作選單與外掛管理，不持有額外系統特權。',
      proc3Role: '視窗與掛鉤',
      proc3Name: 'Lertaro.Service --hook',
      proc3Desc: '獨立輔助程序，負責低階全域鍵鼠監聽與視窗配接。預設以一般使用者權限執行；管理員帳戶可在設定中按需啟用提權，以跨 UIPI 適配管理員視窗。',

      compatTitle: '系統相容與生態支援',
      compatSubtitle: '面向 Windows 桌面工作流的整合與外部工具協作',
      osTitle: '🖥️ 作業系統支援',
      osDesc: '支援 Windows 10 與 Windows 11，提供原生 x64（Intel / AMD）與 ARM64（Windows on ARM）版本。',
      fmTitle: '📂 檔案管理員掛載',
      fmDesc: '支援 Windows 檔案總管、Total Commander、Directory Opus、XYplorer、xplorer²、Files、OneCommander、Arke、tessoa 等工具。',
      toolsTitle: '🔌 生產力工具連動',
      toolsDesc: '按 Alt+P 使用內建預覽面板（可選接入第三方 QuickLook），內建 LocalSend 區域網路傳輸，並提供 Flow Launcher 社群外掛橋接。',

      faqTitle: '常見問題與解答',
      faqSubtitle: '關於程序架構、系統服務、可攜版與連線行為的說明',
      faqs: [
        {
          q: '為什麼需要安裝背景 Windows 服務？',
          a: '背景服務以 LocalSystem 權限讀取 NTFS / ReFS 的 USN Journal 與 MFT，無需每次開啟介面都彈出 UAC 確認，同時避免讓前景 UI 程序持有不必要的系統特權。'
        },
        {
          q: 'Lertaro 與 Everything、Listary 的主要區別是什麼？',
          a: 'Lertaro 將檔案對話方塊整合、快速導航與模糊搜尋，與背景 USN / MFT 索引、.NET 10 開源外掛生態及內建磁碟空間分析整合在同一套工具中。'
        },
        {
          q: '可攜版（Portable）與安裝版（Installer）有什麼區別？',
          a: '安裝版由精靈自動設定執行階段與系統整合；可攜版解壓後執行，首次啟動同樣需要管理員確認以安裝背景索引服務並鎖定程式目錄，刪除前需先執行 portable-cleanup.bat 清理服務。'
        },
        {
          q: '檢索資料會上傳到雲端或產生遙測嗎？',
          a: '不會。本機檔案索引與檢索完全離線執行，不包含遙測或統計回報。網頁搜尋、翻譯與更新檢查等功能按需連線，LocalSend 僅使用區域網路。'
        }
      ],

      commTitle: '開源社群與參與貢獻',
      commSubtitle: 'Lertaro 採用開源協議發布，歡迎參與程式碼貢獻、外掛開發與問題回饋',
      commGithubTitle: 'GitHub 原始碼倉庫',
      commGithubDesc: '查看專案原始碼、Release 發行版與提交歷程',
      commIssuesTitle: '提交回饋與建議',
      commIssuesDesc: '遇到 Bug 或有新功能想法？歡迎提交 Issue 與討論',
      commDevTitle: '外掛開發指南',
      commDevDesc: '基於 .NET 10 SDK 撰寫你的第一個專屬擴充外掛',
      commDonateTitle: '贊助與支援',
      commDonateDesc: '如果 Lertaro 提升了你的工作效率，歡迎贊助支援'
    }
  } else if (lang.value === 'ja-JP') {
    return {
      archTitle: '3 プロセス分離アーキテクチャ',
      archSubtitle: '権限境界を分け、バックグラウンドインデックス・UI・ウィンドウフックを分離',
      archLink: 'アーキテクチャの詳細ドキュメントを見る →',
      proc1Role: 'SYSTEM サービス',
      proc1Name: 'Lertaro.Service',
      proc1Desc: 'LocalSystem 権限でバックグラウンド常駐し、NTFS / ReFS の USN ジャーナルと $MFT を読み取り、FAT32 / exFAT の変更監視と名前付きパイプによる検索応答を担います。',
      proc2Role: 'ユーザーアプリ',
      proc2Name: 'Lertaro.App',
      proc2Desc: '標準ユーザー権限で動作する WPF デスクトップアプリ。クイック検索、フル検索ウィンドウ、設定画面、アクションメニュー、プラグイン管理を担当します。',
      proc3Role: 'フック＆統合',
      proc3Name: 'Lertaro.Service --hook',
      proc3Desc: 'キーボード・マウスフックとウィンドウ連携を担う独立補助プロセス。既定では標準権限で動作し、管理者アカウントが設定で有効にした場合のみ昇格して管理者ウィンドウに対応します。',

      compatTitle: 'システム互換性とツール連携',
      compatSubtitle: 'Windows デスクトップ作業向けの統合と外部ツール連携',
      osTitle: '🖥️ OS サポート',
      osDesc: 'Windows 10 および Windows 11 に対応。x64（Intel / AMD）と ARM64（Windows on ARM）のネイティブバイナリを提供します。',
      fmTitle: '📂 ファイラー統合',
      fmDesc: 'エクスプローラー、Total Commander、Directory Opus、XYplorer、xplorer²、Files、OneCommander、Arke、tessoa などに対応。',
      toolsTitle: '🔌 外部ツール連携',
      toolsDesc: 'Alt+P で内蔵プレビューパネルを表示（独立版 QuickLook との任意連携にも対応）。LocalSend LAN 転送や Flow Launcher プラグインブリッジも備えています。',

      faqTitle: 'よくある質問 (FAQ)',
      faqSubtitle: 'プロセス構成、バックグラウンドサービス、ポータブル版、通信についての案内',
      faqs: [
        {
          q: 'なぜバックグラウンド Windows サービスが必要なのですか？',
          a: 'NTFS / ReFS の USN ジャーナルと MFT を LocalSystem 権限で読み取ることで、起動ごとの UAC 確認を避けつつ UI プロセスに不要な特権を持たせないためです。'
        },
        {
          q: 'Everything や Listary との主な違いは何ですか？',
          a: 'Lertaro はファイルダイアログ統合・クイックナビゲーション・あいまい検索に加え、USN / MFT バックグラウンドインデックス、.NET 10 プラグイン機構、内蔵の容量分析を 1 つにまとめています。'
        },
        {
          q: 'ポータブル版とインストーラー版の違いは何ですか？',
          a: 'インストーラー版はランタイムや統合設定を自動構成します。ポータブル版は展開して起動できますが、初回起動時にサービス登録のための管理者承認とフォルダー保護が行われます。削除前に portable-cleanup.bat を実行してください。'
        },
        {
          q: '検索データがクラウドに送信されたりテレメトリが収集されたりしますか？',
          a: 'いいえ。ローカルファイルのインデックスと検索はオフラインで完結し、テレメトリは送信しません。Web 検索・翻訳・更新確認は必要時のみインターネットを使い、LocalSend はローカルネットワークを使います。'
        }
      ],

      commTitle: 'オープンソースコミュニティと貢献',
      commSubtitle: 'Lertaro はオープンソースで開発されています。改善やプラグインの提案を歓迎します',
      commGithubTitle: 'GitHub リポジトリ',
      commGithubDesc: 'ソースコード、リリース一覧、コミット履歴の確認',
      commIssuesTitle: 'フィードバックと提案',
      commIssuesDesc: 'バグ報告や新機能の提案は Issue よりお寄せください',
      commDevTitle: 'プラグイン開発ガイド',
      commDevDesc: '.NET 10 SDK を使って独自の拡張機能を作成',
      commDonateTitle: 'スポンサーと支援',
      commDonateDesc: 'Lertaro が役立っている場合、開発支援をご検討ください'
    }
  } else if (lang.value === 'ko-KR') {
    return {
      archTitle: '3 프로세스 격리 아키텍처',
      archSubtitle: '권한 경계를 분리해 백그라운드 인덱싱, 데스크톱 UI, 창 훅을 격리',
      archLink: '아키텍처 상세 문서 보기 →',
      proc1Role: 'SYSTEM 서비스',
      proc1Name: 'Lertaro.Service',
      proc1Desc: 'LocalSystem 권한으로 백그라운드에서 실행되며 NTFS / ReFS의 USN 저널과 $MFT를 읽고 FAT32 / exFAT 변경 사항을 감시하며 명명된 파이프로 읽기 전용 검색을 제공합니다.',
      proc2Role: '사용자 UI 앱',
      proc2Name: 'Lertaro.App',
      proc2Desc: '표준 사용자 세션에서 동작하는 WPF 데스크톱 앱으로 빠른 검색, 전체 검색 창, 설정, 동작 메뉴, 플러그인 관리를 담당합니다.',
      proc3Role: '창 도킹 및 Hook',
      proc3Name: 'Lertaro.Service --hook',
      proc3Desc: '전역 키보드·마우스 훅과 창 어댑터를 담당하는 독립 보조 프로세스입니다. 기본은 표준 권한으로 실행되며, 관리자 계정이 설정에서 켠 경우에만 권한을 상승시켜 관리자 창을 지원합니다.',

      compatTitle: '시스템 호환성 및 생태계 연동',
      compatSubtitle: 'Windows 데스크톱 작업 흐름 통합과 외부 도구 연동',
      osTitle: '🖥️ 운영체제 지원',
      osDesc: 'Windows 10 및 Windows 11을 지원하며 x64(Intel / AMD)와 ARM64(Windows on ARM) 네이티브 빌드를 제공합니다.',
      fmTitle: '📂 파일 관리자 연동',
      fmDesc: 'Windows 파일 탐색기, Total Commander, Directory Opus, XYplorer, xplorer², Files, OneCommander, Arke, tessoa 등을 지원합니다.',
      toolsTitle: '🔌 생산성 도구 연동',
      toolsDesc: 'Alt+P로 내장 미리보기 패널을 열고(독립 QuickLook 브리지 선택 가능), LocalSend LAN 전송과 Flow Launcher 커뮤니티 플러그인 브리지를 지원합니다.',

      faqTitle: '자주 묻는 질문 (FAQ)',
      faqSubtitle: '프로세스 구조, 백그라운드 서비스, 포터블 버전, 네트워크 동작 안내',
      faqs: [
        {
          q: '왜 백그라운드 Windows 서비스가 필요한가요?',
          a: 'LocalSystem 권한으로 NTFS / ReFS의 USN 저널과 MFT를 읽어 매번 UAC 확인을 띄우지 않으면서도, UI 프로세스에는 불필요한 시스템 권한을 주지 않기 위해서입니다.'
        },
        {
          q: 'Everything, Listary와의 주요 차이점은 무엇인가요?',
          a: 'Lertaro는 파일 대화상자 통합, 빠른 탐색, 퍼지 검색에 더해 백그라운드 USN / MFT 인덱싱, .NET 10 오픈소스 플러그인 SDK, 내장 디스크 공간 분석을 하나로 제공합니다.'
        },
        {
          q: '포터블 버전과 인스톨러 버전의 차이는 무엇인가요?',
          a: '인스톨러 버전은 런타임과 시스템 통합을 자동으로 구성합니다. 포터블 버전은 압축을 풀어 바로 실행할 수 있지만 첫 실행 시 서비스 등록을 위한 관리자 승인과 폴더 보호가 수행되며, 삭제 전 portable-cleanup.bat를 실행해야 합니다.'
        },
        {
          q: '검색 데이터가 클라우드로 전송되거나 원격 측정이 수집되나요?',
          a: '아니요. 로컬 파일 인덱싱과 검색은 오프라인으로 동작하며 원격 측정을 수집하지 않습니다. 웹 검색, 번역, 업데이트 확인은 필요할 때만 인터넷을 사용하며 LocalSend는 로컬 네트워크만 사용합니다.'
        }
      ],

      commTitle: '오픈소스 커뮤니티 및 기여',
      commSubtitle: 'Lertaro는 오픈소스로 개발됩니다. 코드 기여, 플러그인 제작 및 피드백을 환영합니다',
      commGithubTitle: 'GitHub 저장소',
      commGithubDesc: '소스 코드, 릴리스 내역 및 커밋 기록 확인',
      commIssuesTitle: '피드백 및 이슈 등록',
      commIssuesDesc: '버그 신고 및 새로운 기능 제안을 남겨주세요',
      commDevTitle: '플러그인 개발 가이드',
      commDevDesc: '.NET 10 SDK를 활용한 맞춤형 확장 기능 제작',
      commDonateTitle: '후원 및 지원',
      commDonateDesc: 'Lertaro가 유용하셨다면 개발 후원을 검토해 보세요'
    }
  } else if (lang.value === 'es-ES') {
    return {
      archTitle: 'Arquitectura de aislamiento de 3 procesos',
      archSubtitle: 'Separa privilegios entre la indexación en segundo plano, la interfaz de usuario y el gancho de ventanas',
      archLink: 'Ver documento de arquitectura completo →',
      proc1Role: 'Servicio SYSTEM',
      proc1Name: 'Lertaro.Service',
      proc1Desc: 'Se ejecuta en segundo plano como LocalSystem para leer el USN Journal y $MFT en NTFS/ReFS, vigilar cambios en FAT32/exFAT y atender consultas de solo lectura por canalizaciones con nombre.',
      proc2Role: 'App de usuario',
      proc2Name: 'Lertaro.App',
      proc2Desc: 'Aplicación WPF en sesión estándar de usuario que aloja la búsqueda rápida, la ventana completa, la configuración, los menús de acciones y los plugins sin privilegios elevados.',
      proc3Role: 'Hook y diálogos',
      proc3Name: 'Lertaro.Service --hook',
      proc3Desc: 'Proceso auxiliar independiente para los ganchos globales de teclado/ratón y adaptadores de ventana. Se ejecuta sin elevación por defecto; las cuentas de administrador pueden activar la elevación en Configuración para ventanas elevadas.',

      compatTitle: 'Compatibilidad y ecosistema',
      compatSubtitle: 'Integración con flujos de trabajo de escritorio en Windows y herramientas externas',
      osTitle: '🖥️ Sistemas operativos',
      osDesc: 'Compatible con Windows 10 y Windows 11, con compilaciones nativas para x64 (Intel / AMD) y ARM64 (Windows on ARM).',
      fmTitle: '📂 Gestores de archivos',
      fmDesc: 'Compatible con el Explorador de Windows, Total Commander, Directory Opus, XYplorer, xplorer², Files, OneCommander, Arke, tessoa y más.',
      toolsTitle: '🔌 Ecosistema y productividad',
      toolsDesc: 'Panel de vista previa integrado con Alt+P (con puente opcional para QuickLook), transferencias LAN con LocalSend y puente para plugins de Flow Launcher.',

      faqTitle: 'Preguntas frecuentes (FAQ)',
      faqSubtitle: 'Aclaraciones sobre arquitectura, servicio en segundo plano, versión portable y red',
      faqs: [
        {
          q: '¿Por qué se utiliza un servicio de Windows en segundo plano?',
          a: 'El servicio lee el USN Journal y la MFT como LocalSystem sin pedir confirmaciones UAC repetidas y mantiene la interfaz de usuario sin privilegios innecesarios.'
        },
        {
          q: '¿En qué se diferencia Lertaro de Everything y Listary?',
          a: 'Lertaro combina la integración en diálogos de archivos, la navegación rápida y la búsqueda difusa con un índice en segundo plano basado en USN/MFT, un SDK de plugins en .NET 10 y un analizador de espacio en disco.'
        },
        {
          q: '¿Cuál es la diferencia entre el instalador y la versión portable?',
          a: 'El instalador configura el runtime y la integración automáticamente. La versión portable se descomprime y ejecuta, pero el primer inicio también pide permiso de administrador para registrar el servicio y proteger la carpeta; ejecuta portable-cleanup.bat antes de borrarla.'
        },
        {
          q: '¿Se envían datos de búsqueda a la nube o telemetría?',
          a: 'No. La indexación y búsqueda local funcionan sin conexión y sin telemetría. La búsqueda web, la traducción y la comprobación de actualizaciones usan internet solo cuando corresponde, y LocalSend usa la red local.'
        }
      ],

      commTitle: 'Comunidad y contribución',
      commSubtitle: 'Lertaro es un proyecto de código abierto. Agradecemos contribuciones, sugerencias y desarrollo de plugins',
      commGithubTitle: 'Repositorio en GitHub',
      commGithubDesc: 'Explora el código fuente, versiones publicadas e historial',
      commIssuesTitle: 'Reportar errores y sugerencias',
      commIssuesDesc: '¿Tienes una idea o encontraste un error? Abre un Issue',
      commDevTitle: 'Guía de plugins',
      commDevDesc: 'Crea tu primera extensión con el SDK de .NET 10',
      commDonateTitle: 'Donaciones y soporte',
      commDonateDesc: 'Si Lertaro mejora tu productividad, apoya el proyecto'
    }
  } else {
    // English default
    return {
      archTitle: '3-Process Isolation Architecture',
      archSubtitle: 'Clear privilege boundaries separate background indexing, the desktop UI, and window hooks',
      archLink: 'Read full architecture documentation →',
      proc1Role: 'SYSTEM Service',
      proc1Name: 'Lertaro.Service',
      proc1Desc: 'Runs as LocalSystem in the background to read NTFS/ReFS USN Change Journals and $MFT tables, monitor FAT32/exFAT changes, and serve read-only queries over named pipes.',
      proc2Role: 'User-Mode UI',
      proc2Name: 'Lertaro.App',
      proc2Desc: 'Standard user-session WPF application hosting the Quick Search bar, Full Search window, settings center, action menus, and plugin loader without elevated privileges.',
      proc3Role: 'Hook & Docking',
      proc3Name: 'Lertaro.Service --hook',
      proc3Desc: 'Isolated helper managing global keyboard/mouse hooks and window adapters. Runs unelevated by default; administrator accounts can opt into elevation in Settings to interact with elevated windows across UIPI.',

      compatTitle: 'Compatibility & Supported Integrations',
      compatSubtitle: 'Desktop workflow integration and collaboration with external tools',
      osTitle: '🖥️ Operating Systems',
      osDesc: 'Supports Windows 10 and Windows 11, with native builds for both x64 (Intel / AMD) and ARM64 (Windows on ARM).',
      fmTitle: '📂 File Managers',
      fmDesc: 'Supports Windows File Explorer, Total Commander, Directory Opus, XYplorer, xplorer², Files, OneCommander, Arke, tessoa, and more.',
      toolsTitle: '🔌 Productivity Ecosystem',
      toolsDesc: 'Built-in preview panel via Alt+P (with an optional QuickLook bridge), local network transfers with LocalSend, and Flow Launcher plugin compatibility.',

      faqTitle: 'Frequently Asked Questions (FAQ)',
      faqSubtitle: 'Key details on process isolation, the background service, portable installs, and network usage',
      faqs: [
        {
          q: 'Why does Lertaro use a background Windows Service?',
          a: 'The background service reads NTFS/ReFS USN Change Journals and MFT data under LocalSystem without repeated UAC prompts, while keeping high privileges out of the user interface process.'
        },
        {
          q: 'How does Lertaro differ from Everything and Listary?',
          a: 'Lertaro combines file dialog docking, Quick Navigation, and fuzzy search with background USN/MFT indexing, an open .NET 10 Plugin SDK, and a built-in Treemap disk space analyzer.'
        },
        {
          q: 'What is the difference between Installer and Portable versions?',
          a: 'The Installer sets up the runtime and system integration automatically. The Portable edition unzips into a folder, but first launch still asks for administrator approval to install the indexing service and lock the folder; run portable-cleanup.bat before deleting it.'
        },
        {
          q: 'Are search queries or file data sent to the cloud?',
          a: 'No. Local file indexing and search work offline with zero telemetry. Optional features such as web search, translation, and update checks use the internet as needed, and LocalSend uses your local network.'
        }
      ],

      commTitle: 'Open Source Community & Contributing',
      commSubtitle: 'Lertaro is free and open source. Code contributions, plugin development, and feedback are always welcome',
      commGithubTitle: 'GitHub Repository',
      commGithubDesc: 'Browse source code, release binaries, and commit history',
      commIssuesTitle: 'Feedback & Issues',
      commIssuesDesc: 'Found a bug or have a feature idea? Open an issue',
      commDevTitle: 'Plugin Developer Guide',
      commDevDesc: 'Build your custom extensions with the .NET 10 SDK',
      commDonateTitle: 'Donate & Support',
      commDonateDesc: 'If Lertaro boosts your daily workflow, consider supporting development'
    }
  }
})
</script>

<template>
  <div class="practical-container">
    <!-- Section 1: 3-Process Architecture -->
    <section class="sub-section">
      <div class="sub-header">
        <h2 class="sub-title">{{ content.archTitle }}</h2>
        <p class="sub-desc">{{ content.archSubtitle }}</p>
      </div>

      <div class="arch-triplet-grid">
        <div class="arch-card">
          <div class="arch-card-top">
            <span class="role-badge system">{{ content.proc1Role }}</span>
            <code class="proc-name">{{ content.proc1Name }}</code>
          </div>
          <p class="arch-desc">{{ content.proc1Desc }}</p>
        </div>

        <div class="arch-card">
          <div class="arch-card-top">
            <span class="role-badge user">{{ content.proc2Role }}</span>
            <code class="proc-name">{{ content.proc2Name }}</code>
          </div>
          <p class="arch-desc">{{ content.proc2Desc }}</p>
        </div>

        <div class="arch-card">
          <div class="arch-card-top">
            <span class="role-badge hook">{{ content.proc3Role }}</span>
            <code class="proc-name">{{ content.proc3Name }}</code>
          </div>
          <p class="arch-desc">{{ content.proc3Desc }}</p>
        </div>
      </div>

      <div class="arch-link-row">
        <a :href="`${localePrefix()}/dev-guide/architecture.html`" class="arch-doc-link">
          {{ content.archLink }}
        </a>
      </div>
    </section>

    <!-- Section 2: Compatibility & Ecosystem Integration -->
    <section class="sub-section">
      <div class="sub-header">
        <h2 class="sub-title">{{ content.compatTitle }}</h2>
        <p class="sub-desc">{{ content.compatSubtitle }}</p>
      </div>

      <div class="compat-triplet-grid">
        <div class="compat-card">
          <h3 class="compat-card-title">{{ content.osTitle }}</h3>
          <p class="compat-card-desc">{{ content.osDesc }}</p>
        </div>

        <div class="compat-card">
          <h3 class="compat-card-title">{{ content.fmTitle }}</h3>
          <p class="compat-card-desc">{{ content.fmDesc }}</p>
        </div>

        <div class="compat-card">
          <h3 class="compat-card-title">{{ content.toolsTitle }}</h3>
          <p class="compat-card-desc">{{ content.toolsDesc }}</p>
        </div>
      </div>
    </section>

    <!-- Section 3: Frequently Asked Questions (FAQ) -->
    <section class="sub-section">
      <div class="sub-header">
        <h2 class="sub-title">{{ content.faqTitle }}</h2>
        <p class="sub-desc">{{ content.faqSubtitle }}</p>
      </div>

      <div class="faq-grid">
        <div v-for="(item, idx) in content.faqs" :key="idx" class="faq-card">
          <div class="faq-q">
            <span class="faq-q-badge">Q</span>
            <h3 class="faq-q-text">{{ item.q }}</h3>
          </div>
          <p class="faq-a">{{ item.a }}</p>
        </div>
      </div>
    </section>

    <!-- Section 4: Community & Contributing -->
    <section class="sub-section">
      <div class="sub-header">
        <h2 class="sub-title">{{ content.commTitle }}</h2>
        <p class="sub-desc">{{ content.commSubtitle }}</p>
      </div>

      <div class="comm-grid">
        <a href="https://github.com/Lertaro/Lertaro" target="_blank" rel="noreferrer" class="comm-card">
          <div class="comm-icon">⭐</div>
          <div class="comm-info">
            <h3 class="comm-name">{{ content.commGithubTitle }}</h3>
            <p class="comm-details">{{ content.commGithubDesc }}</p>
          </div>
        </a>

        <a href="https://github.com/Lertaro/Lertaro/issues" target="_blank" rel="noreferrer" class="comm-card">
          <div class="comm-icon">💬</div>
          <div class="comm-info">
            <h3 class="comm-name">{{ content.commIssuesTitle }}</h3>
            <p class="comm-details">{{ content.commIssuesDesc }}</p>
          </div>
        </a>

        <a :href="`${localePrefix()}/dev-guide/getting-started.html`" class="comm-card">
          <div class="comm-icon">🧩</div>
          <div class="comm-info">
            <h3 class="comm-name">{{ content.commDevTitle }}</h3>
            <p class="comm-details">{{ content.commDevDesc }}</p>
          </div>
        </a>

        <a :href="`${localePrefix()}/user-guide/donate.html`" class="comm-card">
          <div class="comm-icon">☕</div>
          <div class="comm-info">
            <h3 class="comm-name">{{ content.commDonateTitle }}</h3>
            <p class="comm-details">{{ content.commDonateDesc }}</p>
          </div>
        </a>
      </div>
    </section>
  </div>
</template>

<style scoped>
.practical-container {
  max-width: 1152px;
  margin: 48px auto 60px;
  padding: 0 24px;
}

.sub-section {
  margin-bottom: 56px;
}

.sub-header {
  text-align: center;
  max-width: 720px;
  margin: 0 auto 28px;
}

.sub-title {
  font-size: 26px;
  font-weight: 800;
  color: var(--vp-c-text-1);
  margin: 0 0 8px;
  letter-spacing: -0.01em;
}

.sub-desc {
  font-size: 15px;
  color: var(--vp-c-text-2);
  margin: 0;
  line-height: 1.5;
}

/* Architecture Triplet & Compatibility Grid */
.arch-triplet-grid, .compat-triplet-grid {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 18px;
}

.arch-card, .compat-card {
  background: var(--vp-c-bg-soft);
  border: 1px solid var(--vp-c-divider);
  border-radius: 14px;
  padding: 22px 20px;
  display: flex;
  flex-direction: column;
  transition: transform 0.2s ease, border-color 0.2s ease;
}

.arch-card:hover, .compat-card:hover {
  transform: translateY(-2px);
  border-color: var(--vp-c-brand-1);
}

.dark .arch-card, .dark .compat-card {
  background: rgba(22, 27, 34, 0.7);
  border-color: rgba(255, 255, 255, 0.08);
}

.arch-card-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 12px;
}

.role-badge {
  font-size: 11px;
  font-weight: 700;
  padding: 2px 8px;
  border-radius: 6px;
}

.role-badge.system {
  background: rgba(239, 68, 68, 0.12);
  color: #ef4444;
}

.role-badge.user {
  background: rgba(59, 130, 246, 0.12);
  color: #3b82f6;
}

.role-badge.hook {
  background: rgba(16, 185, 129, 0.12);
  color: #10b981;
}

.proc-name {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 12px;
  font-weight: 600;
  color: var(--vp-c-text-1);
}

.arch-desc, .compat-card-desc {
  font-size: 13px;
  line-height: 1.6;
  color: var(--vp-c-text-2);
  margin: 0;
  flex: 1;
}

.arch-link-row {
  margin-top: 18px;
  text-align: center;
}

.arch-doc-link {
  font-size: 13px;
  font-weight: 600;
  color: var(--vp-c-brand-1);
  text-decoration: none;
}

.arch-doc-link:hover {
  text-decoration: underline;
}

.compat-card-title {
  font-size: 15px;
  font-weight: 700;
  color: var(--vp-c-text-1);
  margin: 0 0 10px;
}

/* FAQ Grid */
.faq-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 18px;
}

.faq-card {
  background: var(--vp-c-bg-elv);
  border: 1px solid var(--vp-c-divider);
  border-radius: 14px;
  padding: 20px;
  display: flex;
  flex-direction: column;
  gap: 10px;
  transition: transform 0.2s ease, border-color 0.2s ease;
}

.faq-card:hover {
  transform: translateY(-2px);
  border-color: var(--vp-c-brand-1);
}

.dark .faq-card {
  background: rgba(22, 27, 34, 0.75);
  border-color: rgba(255, 255, 255, 0.08);
}

.faq-q {
  display: flex;
  align-items: flex-start;
  gap: 10px;
}

.faq-q-badge {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 22px;
  height: 22px;
  border-radius: 6px;
  background: var(--vp-c-brand-soft);
  color: var(--vp-c-brand-1);
  font-size: 12px;
  font-weight: 800;
  flex-shrink: 0;
  margin-top: 1px;
}

.faq-q-text {
  font-size: 14px;
  font-weight: 700;
  color: var(--vp-c-text-1);
  margin: 0;
  line-height: 1.45;
}

.faq-a {
  font-size: 13px;
  line-height: 1.65;
  color: var(--vp-c-text-2);
  margin: 0;
  padding-left: 32px;
}

/* Community Grid */
.comm-grid {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  gap: 16px;
}

.comm-card {
  background: var(--vp-c-bg-soft);
  border: 1px solid var(--vp-c-divider);
  border-radius: 14px;
  padding: 18px 16px;
  display: flex;
  align-items: flex-start;
  gap: 12px;
  text-decoration: none !important;
  transition: transform 0.2s ease, border-color 0.2s ease, box-shadow 0.2s ease;
}

.comm-card:hover {
  transform: translateY(-2px);
  border-color: var(--vp-c-brand-1);
  box-shadow: 0 8px 20px -6px rgba(24, 104, 183, 0.12);
}

.dark .comm-card {
  background: rgba(22, 27, 34, 0.7);
  border-color: rgba(255, 255, 255, 0.08);
}

.comm-icon {
  font-size: 22px;
  flex-shrink: 0;
  line-height: 1;
}

.comm-info {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.comm-name {
  font-size: 14px;
  font-weight: 700;
  color: var(--vp-c-text-1);
  margin: 0;
}

.comm-details {
  font-size: 12px;
  color: var(--vp-c-text-3);
  margin: 0;
  line-height: 1.45;
}

@media (max-width: 960px) {
  .arch-triplet-grid, .compat-triplet-grid, .comm-grid {
    grid-template-columns: repeat(2, 1fr);
  }
  .faq-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 640px) {
  .arch-triplet-grid, .compat-triplet-grid, .comm-grid {
    grid-template-columns: 1fr;
  }
}
</style>
