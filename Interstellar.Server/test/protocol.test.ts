import { describe, expect, it } from "vitest";
import {
  encodeAck,
  encodeEvent,
  encodeOpen,
  parseSioPacket,
} from "../src/protocol";
import { normalizeRoom, asInt } from "../src/shared";

describe("socket.io codec", () => {
  it("parses a client event", () => {
    const packet = parseSioPacket('2["signal",{"to":"abc","data":"P2P:e30="}]');
    expect(packet).toEqual({
      type: "2",
      ackId: "",
      event: "signal",
      args: [{ to: "abc", data: "P2P:e30=" }],
    });
  });

  it("parses an event with an ack id", () => {
    const packet = parseSioPacket('212["join","ABC123",1,2,false]');
    expect(packet?.ackId).toBe("12");
    expect(packet?.event).toBe("join");
    expect(packet?.args).toEqual(["ABC123", 1, 2, false]);
  });

  it("parses a namespace connect", () => {
    expect(parseSioPacket("0")).toEqual({ type: "0", ackId: "" });
  });

  it("rejects malformed event JSON", () => {
    expect(parseSioPacket('2["broken"')).toBeNull();
    expect(parseSioPacket("2{}")).toBeNull();
    expect(parseSioPacket("2[]")).toBeNull();
  });

  it("encodes events and acks", () => {
    expect(encodeEvent("setClients", [{ a: 1 }])).toBe(
      '42["setClients",{"a":1}]',
    );
    expect(encodeAck("7", [0, "ABC123"])).toBe('437[0,"ABC123"]');
  });

  it("encodes an Engine.IO v3 open packet", () => {
    const packet = encodeOpen({ sid: "abc" });
    expect(packet[0]).toBe("0");
    const body = JSON.parse(packet.slice(1));
    expect(body).toMatchObject({
      sid: "abc",
      upgrades: [],
      pingInterval: 25_000,
      pingTimeout: 20_000,
    });
  });
});

describe("room codes", () => {
  it("accepts Among Us game ids and BCL codes", () => {
    expect(normalizeRoom("-123456789")).toBe("-123456789");
    expect(normalizeRoom(" abcd12 ")).toBe("ABCD12");
    expect(normalizeRoom(123456)).toBeNull(); // the wire type is a string
  });

  it("rejects path/header injection and empty rooms", () => {
    expect(normalizeRoom("")).toBeNull();
    expect(normalizeRoom("../etc")).toBeNull();
    expect(normalizeRoom("A B")).toBeNull();
    expect(normalizeRoom("A".repeat(33))).toBeNull();
  });

  it("validates integer identity fields", () => {
    expect(asInt(3, 0, 255)).toBe(3);
    expect(asInt(3.5, 0, 255)).toBeNull();
    expect(asInt(-1, 0, 255)).toBeNull();
    expect(asInt("3", 0, 255)).toBeNull();
  });
});
