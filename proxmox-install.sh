#!/usr/bin/env bash
# Keep Clone - Proxmox 원터치 설치 스크립트
#
# Proxmox VE 호스트의 셸(웹 화면: Datacenter > 노드 이름 > Shell)에서 root 로 실행하세요.
# LXC 컨테이너를 새로 만들고, 앱을 내려받아 설치하고, 접속 주소를 알려 줍니다.
#
#   bash -c "$(wget -qLO - https://raw.githubusercontent.com/아이디/keep-clone/main/deploy/proxmox-install.sh)"
#   (저장소가 Private 이면 위 방식 대신, 이 파일 내용을 호스트 셸에 붙여 넣어 `bash 파일명` 으로 실행)
#
# 질문 없이 실행하려면 환경변수로 미리 지정하세요 (모두 선택, 저장소 주소만 필수):
#   KEEP_REPO=https://github.com/아이디/keep-clone   KEEP_BRANCH=main
#   KEEP_GIT_TOKEN=...            Private 저장소용 GitHub 토큰
#   KEEP_ADMIN_USER / KEEP_ADMIN_PASSWORD   관리자 계정 (비우면 첫 접속 화면에서 생성)
#   CT_ID CT_HOSTNAME CT_DISK(GB) CT_RAM(MB) CT_CORES CT_BRIDGE CT_STORAGE CT_TEMPLATE_STORAGE
#   CT_IP=192.168.0.50/24 CT_GW=192.168.0.1   (비우면 DHCP)
set -Eeuo pipefail

C_G=$'\e[32m'; C_Y=$'\e[33m'; C_R=$'\e[31m'; C_0=$'\e[0m'
msg()  { echo "${C_G}==>${C_0} $*"; }
warn() { echo "${C_Y}!!${C_0} $*" >&2; }
die()  { echo "${C_R}오류:${C_0} $*" >&2; exit 1; }

CREATED=0
SETUP_FILE=""
on_err() {
  echo >&2
  warn "설치 중 문제가 생겼습니다. (위 메시지를 확인하세요)"
  if [[ $CREATED -eq 1 ]]; then
    warn "만들어진 컨테이너 ${CT_ID} 를 지우고 처음부터 다시 하려면:  pct stop ${CT_ID}; pct destroy ${CT_ID} --purge"
  fi
}
cleanup() { [[ -n "$SETUP_FILE" ]] && rm -f "$SETUP_FILE"; }
trap on_err ERR
trap cleanup EXIT

have_tty() { (exec </dev/tty) 2>/dev/null; }
ask() { # ask 변수명 "질문" [기본값] [secret]
  local var=$1 prompt=$2 def=${3:-} secret=${4:-} ans=""
  if [[ -z "${!var:-}" ]] && have_tty; then
    if [[ -n "$secret" ]]; then
      read -rsp "$prompt" ans </dev/tty || true; echo >/dev/tty
    else
      read -rp "$prompt" ans </dev/tty || true
    fi
  fi
  printf -v "$var" '%s' "${ans:-${!var:-$def}}"
}

# ---------------------------------------------------------------- 사전 점검
[[ $EUID -eq 0 ]] || die "root 로 실행해 주세요."
for c in pct pveam pvesh pvesm; do
  command -v "$c" >/dev/null 2>&1 || die "Proxmox VE 호스트에서 실행해야 합니다. ('$c' 명령이 없습니다)"
done

KEEP_REPO="${KEEP_REPO:-}"; KEEP_BRANCH="${KEEP_BRANCH:-main}"; KEEP_GIT_TOKEN="${KEEP_GIT_TOKEN:-}"
KEEP_ADMIN_USER="${KEEP_ADMIN_USER:-}"; KEEP_ADMIN_PASSWORD="${KEEP_ADMIN_PASSWORD:-}"

echo
echo "${C_G}Keep Clone 원터치 설치${C_0}  (Proxmox 에 LXC 컨테이너를 새로 만듭니다)"
echo
ask KEEP_REPO "GitHub 저장소 주소 (예: https://github.com/아이디/keep-clone): "
KEEP_REPO="${KEEP_REPO%/}"; KEEP_REPO="${KEEP_REPO%.git}"
[[ -n "$KEEP_REPO" ]] || die "저장소 주소가 필요합니다."
[[ "$KEEP_REPO" =~ ^https://[A-Za-z0-9._-]+(/[A-Za-z0-9._-]+)+$ ]] || die "저장소 주소 형식이 올바르지 않습니다. 예) https://github.com/아이디/keep-clone"
[[ "$KEEP_BRANCH" =~ ^[A-Za-z0-9._/-]+$ ]] || die "브랜치 이름이 올바르지 않습니다."

ask KEEP_GIT_TOKEN "Private 저장소면 GitHub 토큰 입력 (공개 저장소면 그냥 Enter): " "" secret
[[ -z "$KEEP_GIT_TOKEN" || "$KEEP_GIT_TOKEN" =~ ^[A-Za-z0-9_]+$ ]] || die "토큰 형식이 올바르지 않습니다."

ask KEEP_ADMIN_USER "관리자 아이디 (Enter = 접속 후 화면에서 직접 만들기): "
if [[ -n "$KEEP_ADMIN_USER" ]]; then
  [[ "$KEEP_ADMIN_USER" =~ ^[A-Za-z0-9._@-]{2,32}$ ]] || die "아이디는 영문/숫자/._-@ 2~32자만 가능합니다. (한글 아이디는 접속 후 화면에서 만드세요)"
  ask KEEP_ADMIN_PASSWORD "관리자 비밀번호 (4자 이상): " "" secret
  [[ "$KEEP_ADMIN_PASSWORD" =~ ^[^\"\'\\\$\`[:space:]]{4,}$ ]] || die "비밀번호는 4자 이상이고 공백과 따옴표, 역슬래시, \$, 백틱 문자는 쓸 수 없습니다."
else
  KEEP_ADMIN_PASSWORD=""
fi

CT_HOSTNAME="${CT_HOSTNAME:-keep}"; CT_DISK="${CT_DISK:-4}"; CT_RAM="${CT_RAM:-512}"
CT_CORES="${CT_CORES:-1}"; CT_BRIDGE="${CT_BRIDGE:-vmbr0}"
[[ "$CT_HOSTNAME" =~ ^[A-Za-z0-9-]+$ ]] || die "호스트 이름이 올바르지 않습니다."
for v in CT_DISK CT_RAM CT_CORES; do [[ "${!v}" =~ ^[0-9]+$ ]] || die "$v 는 숫자여야 합니다."; done
[[ "$CT_BRIDGE" =~ ^[A-Za-z0-9._-]+$ ]] || die "CT_BRIDGE 값이 올바르지 않습니다."

CT_ID="${CT_ID:-$(pvesh get /cluster/nextid | tr -d '"[:space:]')}"
[[ "$CT_ID" =~ ^[0-9]+$ ]] || die "사용할 수 있는 컨테이너 ID 를 찾지 못했습니다."
if pct status "$CT_ID" >/dev/null 2>&1; then die "컨테이너 ID ${CT_ID} 가 이미 사용 중입니다. CT_ID=번호 로 다른 ID 를 지정하세요."; fi

if [[ -n "${CT_IP:-}" ]]; then
  [[ "$CT_IP" =~ ^[0-9.]+/[0-9]+$ ]] || die "CT_IP 는 192.168.0.50/24 형식이어야 합니다."
  [[ -z "${CT_GW:-}" || "$CT_GW" =~ ^[0-9.]+$ ]] || die "CT_GW 형식이 올바르지 않습니다."
  NET="name=eth0,bridge=${CT_BRIDGE},ip=${CT_IP}${CT_GW:+,gw=${CT_GW}}"
else
  NET="name=eth0,bridge=${CT_BRIDGE},ip=dhcp"
fi

# ---------------------------------------------------------------- 저장소(스토리지) 선택
pick_storage() { # pick_storage content 선호이름
  local list; list=$(pvesm status -content "$1" 2>/dev/null | awk 'NR>1 {print $1}')
  if grep -qx "$2" <<<"$list"; then echo "$2"; else head -n1 <<<"$list"; fi
}
CT_STORAGE="${CT_STORAGE:-$(pick_storage rootdir local-lvm)}"
CT_TEMPLATE_STORAGE="${CT_TEMPLATE_STORAGE:-$(pick_storage vztmpl local)}"
[[ -n "$CT_STORAGE" ]] || die "컨테이너 디스크를 만들 스토리지를 찾지 못했습니다. CT_STORAGE=이름 으로 지정하세요."
[[ -n "$CT_TEMPLATE_STORAGE" ]] || die "템플릿 스토리지를 찾지 못했습니다. CT_TEMPLATE_STORAGE=이름 으로 지정하세요."

# ---------------------------------------------------------------- 템플릿
msg "Debian 12 템플릿 확인 (스토리지: ${CT_TEMPLATE_STORAGE})"
pveam update >/dev/null 2>&1 || warn "템플릿 목록 갱신에 실패했습니다. 이미 받은 템플릿이 있으면 계속 진행합니다."
TEMPLATE="${CT_TEMPLATE:-$(pveam available --section system 2>/dev/null | awk '$2 ~ /^debian-12-standard/ {print $2}' | sort -V | tail -n1)}"
if [[ -z "$TEMPLATE" ]]; then
  TEMPLATE=$(pveam list "$CT_TEMPLATE_STORAGE" 2>/dev/null | awk '{print $1}' | sed 's#.*/##' | grep '^debian-12-standard' | sort -V | tail -n1 || true)
fi
[[ -n "$TEMPLATE" ]] || die "Debian 12 템플릿을 찾지 못했습니다. 인터넷 연결을 확인하세요."
if ! pveam list "$CT_TEMPLATE_STORAGE" 2>/dev/null | awk '{print $1}' | grep -q "/${TEMPLATE}\$"; then
  msg "템플릿 내려받는 중: ${TEMPLATE}"
  pveam download "$CT_TEMPLATE_STORAGE" "$TEMPLATE"
fi

# ---------------------------------------------------------------- 컨테이너 생성
CT_PASSWORD="$(head -c 18 /dev/urandom | base64 | tr -dc 'A-Za-z0-9')"
msg "컨테이너 생성: ID ${CT_ID}, 이름 ${CT_HOSTNAME}, 디스크 ${CT_DISK}GB(${CT_STORAGE}), 메모리 ${CT_RAM}MB"
pct create "$CT_ID" "${CT_TEMPLATE_STORAGE}:vztmpl/${TEMPLATE}" \
  --hostname "$CT_HOSTNAME" --cores "$CT_CORES" --memory "$CT_RAM" --swap 256 \
  --rootfs "${CT_STORAGE}:${CT_DISK}" --net0 "$NET" \
  --unprivileged 1 --features nesting=1 --onboot 1 --ostype debian \
  --password "$CT_PASSWORD" --tags keep --description "Keep Clone (메모 앱)"
CREATED=1

msg "컨테이너 시작"
pct start "$CT_ID"

msg "네트워크 연결을 기다리는 중"
ready=0
for _ in $(seq 1 40); do
  if pct exec "$CT_ID" -- getent hosts github.com >/dev/null 2>&1; then ready=1; break; fi
  sleep 3
done
[[ $ready -eq 1 ]] || die "컨테이너가 인터넷에 연결되지 않습니다. 브리지(${CT_BRIDGE})와 DHCP/고정 IP 설정을 확인하세요."

# ---------------------------------------------------------------- 컨테이너 안에서 설치
CLONE_URL="$KEEP_REPO"
[[ -z "$KEEP_GIT_TOKEN" ]] || CLONE_URL="https://${KEEP_GIT_TOKEN}@${KEEP_REPO#https://}"

SETUP_FILE="$(mktemp)"
cat >"$SETUP_FILE" <<EOF
#!/usr/bin/env bash
set -euo pipefail
export DEBIAN_FRONTEND=noninteractive
apt-get update -y
apt-get install -y git ca-certificates
rm -rf /root/keep-clone
git clone --depth 1 --branch $(printf %q "$KEEP_BRANCH") $(printf %q "$CLONE_URL") /root/keep-clone
cat >/usr/local/bin/keep-update <<'UPD'
#!/usr/bin/env bash
# 최신 버전으로 업데이트 (설정과 메모 데이터는 유지됩니다)
set -euo pipefail
cd /root/keep-clone
git pull --ff-only
bash deploy/install-lxc.sh
UPD
chmod +x /usr/local/bin/keep-update
bash /root/keep-clone/deploy/install-lxc.sh $(printf %q "$KEEP_ADMIN_USER") $(printf %q "$KEEP_ADMIN_PASSWORD")
EOF
bash -n "$SETUP_FILE"

msg "컨테이너 안에 앱 설치 중 (1~3분 걸립니다)"
pct push "$CT_ID" "$SETUP_FILE" /root/keep-setup.sh --perms 0700
pct exec "$CT_ID" -- bash /root/keep-setup.sh
pct exec "$CT_ID" -- rm -f /root/keep-setup.sh   # 비밀번호/토큰이 담긴 임시 파일 삭제

# ---------------------------------------------------------------- 결과
IP=""
for _ in $(seq 1 10); do
  IP="$(pct exec "$CT_ID" -- hostname -I 2>/dev/null | awk '{print $1}' || true)"
  [[ -n "$IP" ]] && break
  sleep 2
done

ok=0
for _ in $(seq 1 15); do
  if pct exec "$CT_ID" -- bash -c 'exec 3<>/dev/tcp/127.0.0.1/8080 && printf "GET /healthz HTTP/1.0\r\n\r\n" >&3 && grep -q ok <&3' >/dev/null 2>&1; then ok=1; break; fi
  sleep 2
done

trap - ERR
echo
echo "${C_G}============================================================${C_0}"
if [[ $ok -eq 1 ]]; then echo " 설치 완료! 앱이 정상 동작 중입니다."; else warn "설치는 끝났지만 앱 응답을 확인하지 못했습니다. pct exec ${CT_ID} -- journalctl -u keep -n 50 으로 로그를 확인하세요."; fi
echo
echo "   접속 주소 :  http://${IP:-컨테이너IP}:8080"
[[ -n "$KEEP_ADMIN_USER" ]] && echo "   관리자    :  ${KEEP_ADMIN_USER}" || echo "   처음 접속하면 관리자 계정을 만드는 화면이 나옵니다."
echo
echo "   컨테이너 ID   : ${CT_ID}  (이름 ${CT_HOSTNAME}, 부팅 시 자동 시작)"
echo "   컨테이너 root : ${CT_PASSWORD}   <- 메모해 두세요 (Proxmox 콘솔 로그인용)"
echo "                   호스트에서는 'pct enter ${CT_ID}' 로 비밀번호 없이 들어갈 수 있습니다."
echo
echo "   업데이트      :  pct exec ${CT_ID} -- keep-update"
echo "   로그 확인     :  pct exec ${CT_ID} -- journalctl -u keep -f"
echo "${C_G}============================================================${C_0}"
[[ -z "$KEEP_GIT_TOKEN" ]] || warn "GitHub 토큰은 컨테이너의 /root/keep-clone/.git/config 에 저장되어 업데이트에 쓰입니다."
