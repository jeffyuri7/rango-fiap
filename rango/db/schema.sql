-- O banco do Rango (demonstração da aula 1). Roda na primeira subida do container do PostgreSQL.
-- Um banco só, um esquema por módulo, e um usuário por módulo que só enxerga o próprio esquema:
-- se o módulo Pedidos tentar ler catalogo.itens, o PostgreSQL responde "permission denied for schema catalogo".

CREATE SCHEMA catalogo;
CREATE TABLE catalogo.restaurantes (id int PRIMARY KEY, nome text NOT NULL, lat numeric(8,5), lng numeric(8,5));
CREATE TABLE catalogo.itens (id int PRIMARY KEY, restaurante_id int NOT NULL REFERENCES catalogo.restaurantes(id),
                             nome text NOT NULL, preco numeric(8,2) NOT NULL);

CREATE SCHEMA pedidos;
CREATE TABLE pedidos.pedidos (id bigserial PRIMARY KEY, restaurante_id int NOT NULL, total numeric(8,2) NOT NULL,
                              status text NOT NULL, entregador_id int, criado_em timestamptz NOT NULL DEFAULT now());

CREATE SCHEMA entrega;
CREATE TABLE entrega.posicoes (id bigserial PRIMARY KEY, entregador_id int NOT NULL, lat numeric(8,5), lng numeric(8,5),
                               em timestamptz NOT NULL DEFAULT now());

-- um usuário por módulo
CREATE ROLE catalogo LOGIN PASSWORD 'catalogo';
GRANT USAGE ON SCHEMA catalogo TO catalogo;
GRANT SELECT, UPDATE ON ALL TABLES IN SCHEMA catalogo TO catalogo;

CREATE ROLE pedidos LOGIN PASSWORD 'pedidos';
GRANT USAGE ON SCHEMA pedidos TO pedidos;
GRANT SELECT, INSERT, UPDATE ON pedidos.pedidos TO pedidos;
GRANT USAGE ON SEQUENCE pedidos.pedidos_id_seq TO pedidos;

CREATE ROLE entrega LOGIN PASSWORD 'entrega';
GRANT USAGE ON SCHEMA entrega TO entrega;
GRANT INSERT ON entrega.posicoes TO entrega;
GRANT USAGE ON SEQUENCE entrega.posicoes_id_seq TO entrega;

-- os dados: 20 restaurantes e o 21, o da demonstração do preço (a carga usa só os 20 primeiros)
INSERT INTO catalogo.restaurantes (id, nome, lat, lng)
SELECT g, 'Restaurante ' || g, -22.95 + random() / 10, -47.10 + random() / 10 FROM generate_series(1, 20) g;
INSERT INTO catalogo.restaurantes (id, nome, lat, lng) VALUES (21, 'Restaurante da demonstração', -22.90, -47.06);
-- 12 pratos por restaurante; o id do prato é restaurante × 100 + número do prato (o 1 do restaurante 7 é o 701)
INSERT INTO catalogo.itens (id, restaurante_id, nome, preco)
SELECT r.id * 100 + g, r.id, 'Prato ' || g, round((25 + random() * 30)::numeric, 2)
FROM catalogo.restaurantes r, generate_series(1, 12) g;
