FROM python:3.12-slim

ENV PYTHONUNBUFFERED=1 \
    KEEP_DATA_DIR=/data \
    PORT=8080

WORKDIR /srv
COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt

COPY app/ /srv/app/
WORKDIR /srv/app

VOLUME ["/data"]
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=3s --retries=3 \
  CMD python -c "import urllib.request;urllib.request.urlopen('http://127.0.0.1:8080/healthz')" || exit 1

# 워커는 반드시 1개: SQLite 쓰기, 알림 스케줄러, 잠금 해제 상태가 프로세스 메모리를 공유합니다 (스레드로 동시 처리)
CMD ["gunicorn", "-b", "0.0.0.0:8080", "-w", "1", "--threads", "8", "app:app"]
