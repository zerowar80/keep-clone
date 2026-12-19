#!/usr/bin/env bash
# Debian/Ubuntu LXC(또는 VM) 안에서 root 로 실행하는 설치 스크립트 (Docker 없이 systemd 로 구동)
# 사용법:  bash deploy/install-lxc.sh [관리자아이디 관리자비밀번호]
#   인자를 생략하면 첫 접속 화면에서 관리자 계정을 직접 만듭니다.
set -euo pipefail

if [[ $EUID -ne 0 ]]; then echo "root 로 실행해 주세요."; exit 1; fi

SRC_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ADMIN_USER="${1:-}"
ADMIN_PW="${2:-}"
DEST=/opt/keep

echo "==> 패키지 설치"
apt-get update -y
apt-get install -y python3 python3-venv rsync

echo "==> 사용자/디렉터리 준비"
id keep >/dev/null 2>&1 || useradd --system --home "$DEST" --shell /usr/sbin/nologin keep
mkdir -p "$DEST" /var/lib/keep
rsync -a --delete --exclude data --exclude '__pycache__' "$SRC_DIR/app" "$SRC_DIR/requirements.txt" "$DEST/"

echo "==> 가상환경 구성"
python3 -m venv "$DEST/venv"
"$DEST/venv/bin/pip" install --quiet --upgrade pip
"$DEST/venv/bin/pip" install --quiet -r "$DEST/requirements.txt"

echo "==> 환경 파일"
if [[ ! -f /etc/keep.env ]]; then
  cat > /etc/keep.env <<EOT
KEEP_DATA_DIR=/var/lib/keep
KEEP_ADMIN_USER=${ADMIN_USER}
KEEP_ADMIN_PASSWORD=${ADMIN_PW}
KEEP_ALLOW_SIGNUP=0
KEEP_TRASH_DAYS=7
KEEP_MAX_REVISIONS=10
KEEP_AUTO_BACKUP_HOURS=24
KEEP_AUTO_BACKUP_KEEP=7
# KEEP_RESTORE_MAX_MB=512        # 백업 복원·구글 테이크아웃 가져오기 업로드 크기 제한 (MB)
# KEEP_WEBHOOK_URL=https://ntfy.sh/내토픽
# KEEP_COOKIE_SECURE=1          # HTTPS 프록시 뒤에서 사용할 때
# KEEP_TRUSTED_ORIGINS=keep.example.com
EOT
  chmod 600 /etc/keep.env
else
  echo "/etc/keep.env 가 이미 있어 그대로 둡니다."
fi
chown -R keep:keep /var/lib/keep "$DEST"

echo "==> systemd 등록"
install -m 644 "$SRC_DIR/deploy/keep.service" /etc/systemd/system/keep.service
systemctl daemon-reload
systemctl enable --now keep.service
systemctl restart keep.service

IP=$(hostname -I | awk '{print $1}')
echo
echo "완료! 브라우저에서 http://${IP}:8080 으로 접속하세요."
[[ -z "$ADMIN_USER" ]] && echo "※ 첫 접속 화면에서 관리자 계정을 만들어 주세요."
exit 0
